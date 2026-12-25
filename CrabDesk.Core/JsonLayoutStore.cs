using System.Text.Json;

namespace CrabDesk.Core;

public sealed class JsonLayoutStore : ILayoutStore
{
    internal static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public JsonLayoutStore(string? rootDirectory = null)
    {
        var root = rootDirectory
            ?? Environment.GetEnvironmentVariable("CRABDESK_DATA_DIR")
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CrabDesk");
        Directory.CreateDirectory(root);
        StatePath = Path.Combine(root, "config.json");
    }

    public string StatePath { get; }

    public async Task<CrabDeskState> LoadAsync(CancellationToken cancellationToken = default)
    {
        var state = await TryReadAsync(StatePath, cancellationToken).ConfigureAwait(false)
            ?? await TryReadAsync(StatePath + ".bak", cancellationToken).ConfigureAwait(false)
            ?? CreateDefaultState();

        NormalizeState(state);
        return state;
    }

    public async Task SaveAsync(CrabDeskState state, CancellationToken cancellationToken = default)
    {
        NormalizeState(state);
        var tempPath = StatePath + ".tmp";
        await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, true))
        {
            await JsonSerializer.SerializeAsync(stream, state, SerializerOptions, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (File.Exists(StatePath))
                {
                    File.Copy(StatePath, StatePath + ".bak", true);
                }
                File.Move(tempPath, StatePath, true);
                return;
            }
            catch (Exception exception) when (attempt < 3 && exception is IOException or UnauthorizedAccessException)
            {
                // Windows readers without FileShare.Delete can briefly block
                // the atomic rename. Keep the completed temp file and retry
                // asynchronously instead of losing this preference change.
                await Task.Delay(TimeSpan.FromMilliseconds(40 * (1 << attempt)), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    public static CrabDeskState CreateDefaultState(string monitorId = "primary")
    {
        _ = monitorId;
        return new CrabDeskState
        {
            OrganizationRules = BuiltInOrganizationRules.CreateDefaults()
        };
    }

    private static async Task<CrabDeskState?> TryReadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
            return await JsonSerializer.DeserializeAsync<CrabDeskState>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    internal static void NormalizeState(CrabDeskState state)
    {
        var previousVersion = state.SchemaVersion;
        state.SchemaVersion = 25;
        state.Settings ??= new AppSettings();
        state.Settings.WidgetCenter = WidgetCenterSettings.Normalize(state.Settings.WidgetCenter);
        DesktopWidgets.Normalize(state);
        state.LastKnownDesktopSortMode = state.LastKnownDesktopSortMode?.Trim() ?? string.Empty;
        state.Settings.WindowBackdrop = NormalizeWindowBackdrop(state.Settings.WindowBackdrop);
        state.Settings.DesktopBehavior ??= new DesktopBehaviorSettings();
        state.Settings.Appearance ??= new GlobalAppearanceSettings();
        state.Settings.DefaultBoxAppearance ??= new BoxAppearance();
        state.Settings.Backup ??= new BackupSettings();
        state.Settings.AiClassification ??= new AiClassificationSettings();
        state.Settings.Hotkeys ??= new HotkeySettings();
        state.Settings.Updates ??= new UpdateSettings();
        if (!Enum.IsDefined(state.Settings.Updates.Channel))
        {
            state.Settings.Updates.Channel = UpdateChannel.Stable;
        }
        state.Settings.Updates.CachedETag ??= string.Empty;
        if (!Enum.IsDefined(state.Settings.Updates.LastStatus))
        {
            state.Settings.Updates.LastStatus = UpdateCheckStatus.NotChecked;
        }
        state.Settings.Updates.LastMessage ??= string.Empty;
        state.Settings.Updates.LatestKnownVersion ??= string.Empty;
        state.Settings.Updates.CacheAppVersion ??= string.Empty;
        state.Settings.Updates.CachedReleaseName ??= string.Empty;
        state.Settings.Updates.CachedReleaseNotes ??= string.Empty;
        state.Settings.Updates.CachedReleasePageUrl ??= string.Empty;
        state.Settings.Updates.CachedInstallerUrl ??= string.Empty;
        state.Settings.Updates.CachedSha256Url ??= string.Empty;
        state.Settings.Updates.RepositoryOwner = state.Settings.Updates.RepositoryOwner?.Trim() ?? string.Empty;
        state.Settings.Updates.RepositoryName = state.Settings.Updates.RepositoryName?.Trim() ?? string.Empty;
        state.Settings.AiClassification.BaseUrl = state.Settings.AiClassification.BaseUrl?.Trim() ?? string.Empty;
        state.Settings.AiClassification.ApiKey ??= string.Empty;
        state.Settings.AiClassification.WebSearchApiKey ??= string.Empty;
        state.Settings.AiClassification.Model = state.Settings.AiClassification.Model?.Trim() ?? string.Empty;
        state.Settings.AiClassification.CategoryLabels ??= string.Empty;
        state.Settings.AiClassification.CustomPrompt ??= string.Empty;
        if (previousVersion < 24)
        {
            state.Settings.WidgetTranslation = new WidgetTranslationSettings
            {
                BaseUrl = state.Settings.AiClassification.BaseUrl,
                Model = state.Settings.AiClassification.Model,
                MigratedFromSharedProfile = true
            };
        }
        state.Settings.WidgetTranslation ??= new WidgetTranslationSettings();
        state.Settings.WidgetTranslation.BaseUrl = state.Settings.WidgetTranslation.BaseUrl?.Trim() ?? string.Empty;
        state.Settings.WidgetTranslation.Model = state.Settings.WidgetTranslation.Model?.Trim() ?? string.Empty;
        state.Settings.WidgetTranslation.ApiKey ??= string.Empty;
        state.Settings.WidgetTranslation.PromptTemplate ??= WidgetTranslationSettings.DefaultPromptTemplate;
        if (state.Settings.WidgetTranslation.PromptTemplate == WidgetTranslationSettings.PreviousDefaultPromptTemplate)
            state.Settings.WidgetTranslation.PromptTemplate = WidgetTranslationSettings.DefaultPromptTemplate;
        state.Settings.WidgetTranslation.ConversationIdleMinutes = Math.Clamp(state.Settings.WidgetTranslation.ConversationIdleMinutes, 1, 1440);
        state.Settings.Hotkeys.ShowDesktop ??= new HotkeyBinding
        {
            Modifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt,
            Key = HotkeyKey.D
        };
        state.Settings.Hotkeys.OrganizeDesktop ??= new HotkeyBinding
        {
            Modifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt,
            Key = HotkeyKey.O
        };
        state.Settings.Hotkeys.WidgetCenter ??= new HotkeyBinding
        {
            Modifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt,
            Key = HotkeyKey.W
        };
        NormalizeHotkey(state.Settings.Hotkeys.ShowDesktop, HotkeyKey.D);
        NormalizeHotkey(state.Settings.Hotkeys.OrganizeDesktop, HotkeyKey.O);
        NormalizeHotkey(state.Settings.Hotkeys.WidgetCenter, HotkeyKey.W);
        if (state.Settings.Backup.IntervalHours <= 0)
        {
            state.Settings.Backup.IntervalHours = 24;
        }
        state.Settings.Backup.IntervalHours = Math.Clamp(state.Settings.Backup.IntervalHours, 1, 8760);
        state.Settings.Backup.RetentionDays = Math.Clamp(state.Settings.Backup.RetentionDays, 1, 365);
        state.Settings.Appearance.CornerRadius = Math.Clamp(state.Settings.Appearance.CornerRadius, 0, 20);
        state.Settings.Appearance.WidgetCornerRadius = state.Settings.Appearance.ResolveWidgetCornerRadius();
        state.Settings.Appearance.AcrylicBlurStrength = Math.Clamp(state.Settings.Appearance.AcrylicBlurStrength, 0, 100);
        state.Settings.Appearance.WidgetAcrylic ??= new WidgetAcrylicSettings();
        state.Settings.Appearance.WidgetAcrylic.Normalize();
        state.Settings.DefaultBoxAppearance.BackgroundOpacity = state.Settings.DefaultBoxAppearance
            .ResolveBackgroundOpacity(state.Settings.Appearance.UseAcrylicBoxes);
        state.Settings.Appearance.IconHoverCornerRadius = Math.Clamp(state.Settings.Appearance.IconHoverCornerRadius, 0, 20);
        state.Settings.Appearance.BorderWidth = Math.Clamp(state.Settings.Appearance.BorderWidth, 1, 6);
        state.Settings.Appearance.BorderOpacity = Math.Clamp(state.Settings.Appearance.BorderOpacity, 0, 100);
        if (string.IsNullOrWhiteSpace(state.Settings.Appearance.BorderColor))
        {
            state.Settings.Appearance.BorderColor = "Auto";
        }
        var appearance = state.Settings.Appearance;
        if (!Enum.IsDefined(appearance.IconSkinStyle))
            appearance.IconSkinStyle = IconSkinStyle.Flat;
        appearance.AppIconSizePercent = Math.Clamp(appearance.AppIconSizePercent, AppIconGeometry.MinSize, AppIconGeometry.MaxSize);
        appearance.AppIconCornerPercent = Math.Clamp(appearance.AppIconCornerPercent, AppIconGeometry.MinCorner, AppIconGeometry.MaxCorner);
        if (!IsHexColor(appearance.IconSkinAppPlate))
        {
            appearance.IconSkinAppPlate = "#FFFFFF";
        }
        if (!IsHexColor(appearance.IconSkinFolderPlate))
        {
            appearance.IconSkinFolderPlate = "#DDE6F2";
        }
        if (!IsHexColor(appearance.IconSkinBadgeColor))
        {
            appearance.IconSkinBadgeColor = "#FFFFFF";
        }
        if (previousVersion < 18)
        {
            if (Math.Abs(state.Settings.Appearance.IconHorizontalSpacing - 82) < 0.001)
            {
                state.Settings.Appearance.IconHorizontalSpacing = 76;
            }
            if (Math.Abs(state.Settings.Appearance.IconVerticalSpacing - 88) < 0.001)
            {
                state.Settings.Appearance.IconVerticalSpacing = 80;
            }
        }
        state.Settings.Appearance.IconHorizontalSpacing = Math.Clamp(
            state.Settings.Appearance.IconHorizontalSpacing,
            56,
            160);
        state.Settings.Appearance.IconVerticalSpacing = Math.Clamp(
            state.Settings.Appearance.IconVerticalSpacing,
            56,
            180);
        if (string.IsNullOrWhiteSpace(state.Settings.Appearance.SelectionColor))
        {
            state.Settings.Appearance.SelectionColor = "#FF4A5BB1";
        }
        state.Boxes ??= [];
        // The box text default moved from Segoe UI to Microsoft YaHei UI. An
        // existing install stores the old default explicitly, so without this
        // migration the font change would only ever reach fresh installs.
        // Only the exact old default is rewritten; a deliberately chosen font
        // stays as it is.
        if (previousVersion < 22)
        {
            if (IsLegacyDefaultFont(state.Settings.Appearance.IconLabelFontFamily))
            {
                state.Settings.Appearance.IconLabelFontFamily = BoxAppearance.DefaultFontFamily;
            }
            foreach (var box in state.Boxes)
            {
                box.Appearance ??= new BoxAppearance();
                if (IsLegacyDefaultFont(box.Appearance.TitleFontFamily))
                {
                    box.Appearance.TitleFontFamily = BoxAppearance.DefaultFontFamily;
                }
                if (IsLegacyDefaultFont(box.Appearance.LabelFontFamily))
                {
                    box.Appearance.LabelFontFamily = BoxAppearance.DefaultFontFamily;
                }
            }
        }
        state.Assignments = new Dictionary<string, Guid>(state.Assignments ?? [], StringComparer.OrdinalIgnoreCase);
        state.DesktopIconPositions = new Dictionary<string, DesktopIconPlacement>(
            state.DesktopIconPositions ?? [],
            StringComparer.OrdinalIgnoreCase);
        foreach (var key in state.DesktopIconPositions
                     .Where(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null)
                     .Select(pair => pair.Key)
                     .ToArray())
        {
            state.DesktopIconPositions.Remove(key);
        }
        foreach (var placement in state.DesktopIconPositions.Values)
        {
            placement.MonitorId = placement.MonitorId?.Trim() ?? string.Empty;
            placement.Column = Math.Max(0, placement.Column);
            placement.Row = Math.Max(0, placement.Row);
        }
        state.DesktopIconLayout = new Dictionary<string, DesktopIconLayoutSnapshot>(
            state.DesktopIconLayout ?? [],
            StringComparer.OrdinalIgnoreCase);
        foreach (var key in state.DesktopIconLayout
                     .Where(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null)
                     .Select(pair => pair.Key)
                     .ToArray())
        {
            state.DesktopIconLayout.Remove(key);
        }
        foreach (var placement in state.DesktopIconLayout.Values)
        {
            placement.MonitorId = placement.MonitorId?.Trim() ?? string.Empty;
            placement.Column = Math.Max(0, placement.Column);
            placement.Row = Math.Max(0, placement.Row);
        }
        // Schema 20 stored only manually moved keys. Treat those entries as
        // the initial full snapshot so upgrading does not snap icons back to
        // the old sorted order on the first launch of schema 21.
        if (state.DesktopIconLayout.Count == 0 && state.DesktopIconPositions.Count > 0)
        {
            state.DesktopIconLayout = state.DesktopIconPositions.ToDictionary(
                pair => pair.Key,
                pair => new DesktopIconLayoutSnapshot
                {
                    MonitorId = pair.Value.MonitorId,
                    Column = pair.Value.Column,
                    Row = pair.Value.Row
                },
                StringComparer.OrdinalIgnoreCase);
        }
        state.Organization ??= new OrganizationSettings();
        state.OrganizationRules ??= [];

        if (previousVersion < 14)
        {
            if (state.Assignments.Count == 0 && state.OrganizationRules.Count == 0 &&
                state.Boxes.Count == 2 &&
                state.Boxes.Any(box => box.Title == "常用" && box.Bounds == new LayoutRect(36, 52, 520, 420)) &&
                state.Boxes.Any(box => box.Title == "工作" && box.Bounds == new LayoutRect(584, 52, 360, 250)))
            {
                state.Boxes.Clear();
            }
        }

        foreach (var (rule, index) in state.OrganizationRules.Select((rule, index) => (rule, index)))
        {
            rule.BuiltInId = rule.BuiltInId?.Trim() ?? string.Empty;
            rule.Title = string.IsNullOrWhiteSpace(rule.Title) ? "未命名规则" : rule.Title.Trim();
            rule.NamePattern = string.IsNullOrWhiteSpace(rule.NamePattern) ? "*" : rule.NamePattern.Trim();
            rule.ItemKinds ??= [];
            rule.Extensions = (rule.Extensions ?? [])
                .Where(extension => !string.IsNullOrWhiteSpace(extension))
                .Select(NormalizeExtension)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            rule.Priority = rule.Priority < 0 ? index : rule.Priority;
        }

        // User rules that exactly duplicate a built-in definition (same
        // title, kinds, "*" pattern and extensions) are adopted as the
        // built-in rule first, so the BuiltInId deduplication below merges
        // them instead of leaving semantic duplicates.
        foreach (var definition in BuiltInOrganizationRules.Definitions)
        {
            if (state.OrganizationRules.Any(rule =>
                    string.Equals(rule.BuiltInId, definition.Id, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            var userRule = state.OrganizationRules.FirstOrDefault(rule =>
                BuiltInOrganizationRules.TryAdoptUserRule(rule, definition));
            if (userRule is not null)
            {
                userRule.Priority = definition.Priority;
            }
        }

        // Duplicate built-in rules (same BuiltInId) and exact user-rule
        // copies accumulated from repeated installs or duplication can
        // multiply assignments. Keep one occurrence of each while loading
        // and drop the rest.
        var seenBuiltInIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenRuleShapes = new HashSet<string>(StringComparer.Ordinal);
        for (var index = state.OrganizationRules.Count - 1; index >= 0; index--)
        {
            var rule = state.OrganizationRules[index];
            var builtInId = rule.BuiltInId ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(builtInId))
            {
                if (!seenBuiltInIds.Add(builtInId))
                {
                    state.OrganizationRules.RemoveAt(index);
                }
                continue;
            }
            var shape = string.Join(
                "\u001F",
                rule.Title ?? string.Empty,
                rule.NamePattern ?? string.Empty,
                rule.Action,
                rule.TargetBoxId?.ToString() ?? string.Empty,
                rule.TargetBoxIsExplicit?.ToString() ?? string.Empty,
                string.Join(",", rule.ItemKinds.Select(kind => kind.ToString()).OrderBy(kind => kind)),
                string.Join(",", rule.Extensions.OrderBy(extension => extension, StringComparer.OrdinalIgnoreCase)));
            if (!seenRuleShapes.Add(shape))
            {
                state.OrganizationRules.RemoveAt(index);
            }
        }

        if (previousVersion < 14)
        {
            var builtInTitles = new HashSet<string>(
                ["快捷方式", "目录", "文档", "图片", "压缩包"],
                StringComparer.CurrentCultureIgnoreCase);
            foreach (var rule in state.OrganizationRules.Where(rule => builtInTitles.Contains(rule.Title)).ToArray())
            {
                var box = rule.TargetBoxId is { } target
                    ? state.Boxes.FirstOrDefault(candidate => candidate.Id == target &&
                        string.Equals(candidate.Title, rule.Title, StringComparison.CurrentCultureIgnoreCase))
                    : null;
                if (box is null)
                {
                    continue;
                }
                box.IsAutoGenerated = true;
                if (!state.Assignments.Values.Contains(box.Id))
                {
                    state.Boxes.Remove(box);
                    state.OrganizationRules.Remove(rule);
                }
            }
        }

        if (previousVersion < 2)
        {
            state.MigratedFromLegacyIconTakeover = true;
            state.Assignments.Clear();
            foreach (var box in state.Boxes)
            {
                box.IsSystemBox = false;
                if (box.Title == "未分类")
                {
                    box.Title = "常用";
                }
            }
        }

        if (previousVersion < 17)
        {
            BuiltInOrganizationRules.EnsureRules(state, adoptLegacyDefaults: true);
        }

        // The catch-all "其它" default was removed from BuiltInOrganizationRules.
        // Purge leftovers on every load: EnsureRules above only runs as a one-time
        // schema migration, so existing installs would keep the rule otherwise.
        state.OrganizationRules?.RemoveAll(BuiltInOrganizationRules.IsFallback);

        if (state.Boxes.Count == 0)
        {
            state.Boxes.AddRange(CreateDefaultState().Boxes);
        }

        foreach (var box in state.Boxes)
        {
            box.Title = string.IsNullOrWhiteSpace(box.Title) ? "未命名盒子" : box.Title.Trim();
            box.Appearance ??= new BoxAppearance();
            if (previousVersion < 12 && Math.Abs(box.Appearance.Opacity - 0.88) < 0.001)
            {
                box.Appearance.Opacity = 1;
            }
            if (previousVersion < 12 && box.Appearance.Background.StartsWith("#D9", StringComparison.OrdinalIgnoreCase))
            {
                box.Appearance.Background = "#FF" + box.Appearance.Background[3..];
            }
            box.Appearance.BackgroundOpacity = box.Appearance.ResolveBackgroundOpacity(state.Settings.Appearance.UseAcrylicBoxes);
            box.Appearance.Opacity = Math.Clamp(box.Appearance.Opacity, 0.35, 1);
            box.Appearance.IconSize = Math.Clamp(box.Appearance.IconSize, 24, 96);
            box.Appearance.LabelFontFamily = NormalizeFontFamily(box.Appearance.LabelFontFamily);
            box.Appearance.LabelFontSize = Math.Clamp(box.Appearance.LabelFontSize, 8, 16);
            box.Appearance.TitleBarHeight = Math.Clamp(box.Appearance.TitleBarHeight, 32, 56);
            box.Appearance.TitleFontFamily = NormalizeFontFamily(box.Appearance.TitleFontFamily);
            box.Appearance.TitleFontSize = Math.Clamp(box.Appearance.TitleFontSize, 8, 20);
            if (string.IsNullOrWhiteSpace(box.Appearance.Background))
            {
                box.Appearance.Background = "#FF2A2D32";
            }
            if (string.IsNullOrWhiteSpace(box.Appearance.Accent))
            {
                box.Appearance.Accent = "#FF4EA1D3";
            }
            if (string.IsNullOrWhiteSpace(box.Appearance.TitleColor))
            {
                box.Appearance.TitleColor = "Auto";
            }
            box.ItemOrder ??= [];
            box.ManualTabs ??= [];
            box.ItemTabAssignments = new Dictionary<string, Guid>(
                box.ItemTabAssignments ?? [],
                StringComparer.OrdinalIgnoreCase);
            if (box.MappedFolder is not null)
            {
                box.MappedFolder.Path = string.IsNullOrWhiteSpace(box.MappedFolder.Path)
                    ? string.Empty
                    : Environment.ExpandEnvironmentVariables(box.MappedFolder.Path.Trim());
                box.ManualTabs.Clear();
                box.ItemTabAssignments.Clear();
            }
            else
            {
                var tabIds = new HashSet<Guid>();
                for (var index = box.ManualTabs.Count - 1; index >= 0; index--)
                {
                    var tab = box.ManualTabs[index];
                    tab.Title = tab.Title?.Trim() ?? string.Empty;
                    if (tab.Id == Guid.Empty || string.IsNullOrWhiteSpace(tab.Title))
                    {
                        box.ManualTabs.RemoveAt(index);
                        continue;
                    }
                    if (!tabIds.Add(tab.Id))
                    {
                        box.ManualTabs.RemoveAt(index);
                    }
                }

                var validTabIds = box.ManualTabs.Select(tab => tab.Id).ToHashSet();
                foreach (var itemKey in box.ItemTabAssignments
                             .Where(pair =>
                                 !validTabIds.Contains(pair.Value) ||
                                 !state.Assignments.TryGetValue(pair.Key, out var assignedBoxId) ||
                                 assignedBoxId != box.Id)
                             .Select(pair => pair.Key)
                             .ToArray())
                {
                    box.ItemTabAssignments.Remove(itemKey);
                }
            }

            // Before schema 20, a box could be manually collapsed independently
            // of its hover setting. The display model now has exactly two modes:
            // fixed expanded or hover auto-expand.
            box.IsCollapsed = box.ExpandOnHover;
        }

        if (previousVersion < 19)
        {
            BoxStacking.Normalize(state.Boxes);
        }

        var validBoxIds = state.Boxes.Where(box => !box.IsMappedFolder).Select(box => box.Id).ToHashSet();
        foreach (var key in state.Assignments.Where(pair => !validBoxIds.Contains(pair.Value)).Select(pair => pair.Key).ToArray())
        {
            state.Assignments.Remove(key);
        }
    }

    private static string NormalizeWindowBackdrop(string? value) =>
        value?.Trim() switch
        {
            "MicaAlt" => "MicaAlt",
            "Acrylic" => "Acrylic",
            _ => "Mica"
        };

    private static string NormalizeExtension(string value)
    {
        var extension = value.Trim();
        return extension.StartsWith('.') ? extension.ToLowerInvariant() : "." + extension.ToLowerInvariant();
    }

    private static string NormalizeFontFamily(string? value) =>
        string.IsNullOrWhiteSpace(value) ? BoxAppearance.DefaultFontFamily : value.Trim();

    // The pre-migration default. Compared case-insensitively so a hand-edited
    // state file still migrates.
    private static bool IsLegacyDefaultFont(string? value) =>
        string.Equals(value?.Trim(), "Segoe UI", StringComparison.OrdinalIgnoreCase);

    // A skin plate must be a plain #RRGGBB value; anything else (a hand-edited
    // file, a palette name from an older build) falls back to the default rather
    // than reaching the renderer as an unparseable colour.
    private static bool IsHexColor(string? value) =>
        value is { Length: 7 } && value[0] == '#' &&
        value.Skip(1).All(Uri.IsHexDigit);

    private static void NormalizeHotkey(HotkeyBinding binding, HotkeyKey defaultKey)
    {
        const HotkeyModifiers allowed = HotkeyModifiers.Alt |
            HotkeyModifiers.Control |
            HotkeyModifiers.Shift |
            HotkeyModifiers.Windows;
        binding.Modifiers &= allowed;
        if (binding.Modifiers == HotkeyModifiers.None)
        {
            binding.Modifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt;
        }
        if (!Enum.IsDefined(binding.Key))
        {
            binding.Key = defaultKey;
        }
    }
}
