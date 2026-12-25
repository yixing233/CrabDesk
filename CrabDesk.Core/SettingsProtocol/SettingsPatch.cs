using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrabDesk.Core.SettingsProtocol;

// A missing field means "leave it alone". Reject explicit null, duplicate keys
// and unknown fields before passing any part of a patch to the runtime.
public abstract record SettingsPatch
{
    private static readonly JsonSerializerOptions Strict = new(SettingsProtocolJson.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public sealed record General(
        string? ThemeMode, bool? StartWithWindows, bool? ConfirmDeleteBox, bool? LaunchToTray,
        bool? ShowSystemItems, bool? ShowHiddenFiles, bool? RefreshAfterRename, bool? AnimationEnabled)
        : SettingsPatch;

    public sealed record BoxSurface(
        string? Background, string? Accent, string? SelectionColor, double? BackgroundOpacity,
        bool? UseAcrylic, double? AcrylicBlurStrength, double? CornerRadius, bool? ShowBorder,
        double? BorderWidth, double? BorderOpacity, string? BorderColor, bool? ShowResizeGrip,
        bool? ShowBoxScrollBar, bool? HoverFeedback) : SettingsPatch;

    public sealed record TitleBar(double? Height, string? Color, string? FontFamily, double? FontSize, bool? Bold,
        bool? CompactCollapsed = null, bool? ShowCollapsedDetails = null)
        : SettingsPatch;

    public sealed record Icons(
        double? IconSize, string? LabelFontFamily, double? LabelFontSize, bool? ShowItemLabels,
        double? HighlightCornerRadius, double? HorizontalSpacing, double? VerticalSpacing,
        string? ViewMode, string? SortMode) : SettingsPatch;

    public sealed record DesktopIconLabel(bool? CustomEnabled, string? FontFamily, double? FontSize)
        : SettingsPatch;

    public sealed record IconSkin(
        bool? Enabled, string? Style, bool? ShowShortcutArrow, string? AppPlate, string? FolderPlate,
        string? BadgeColor, int? AppSizePercent = null, int? AppCornerPercent = null) : SettingsPatch;

    public sealed record WidgetAppearance(bool? CenterEnabled, string? CenterThemeMode, double? CornerRadius,
        WidgetAcrylicSnapshot? Acrylic) : SettingsPatch;

    public sealed record ResetAppearance : SettingsPatch;
    public sealed record ResetAppearanceGroup(AppearanceGroup Group) : SettingsPatch;
    public sealed record Backup(bool? DailyBackup, int? IntervalHours, int? RetentionDays, string? Directory) : SettingsPatch;
    public sealed record Updates(bool? CheckOnStartup) : SettingsPatch;
    public sealed record Hotkeys(Dictionary<HotkeyAction, HotkeyBinding> Bindings) : SettingsPatch;

    private sealed record Shortcut(bool? Enabled, string[]? Modifiers, string? Key);

    private static Hotkeys? ParseHotkeys(JsonElement patch)
    {
        var bindings = new Dictionary<HotkeyAction, HotkeyBinding>();
        foreach (var field in patch.EnumerateObject())
        {
            var action = field.Name switch
            {
                "showDesktop" => HotkeyAction.ShowDesktop,
                "organizeDesktop" => HotkeyAction.OrganizeDesktop,
                "widgetCenter" => HotkeyAction.WidgetCenter,
                _ => throw new JsonException()
            };
            var shortcut = field.Value.Deserialize<Shortcut>(Strict);
            if (shortcut?.Enabled is not bool enabled || shortcut.Modifiers is not { Length: > 0 and <= 4 } ||
                field.Value.EnumerateObject().Count() != 3 ||
                !Enum.TryParse<HotkeyKey>(shortcut.Key, out var key) || !Enum.IsDefined(key) || key.ToString() != shortcut.Key)
                return null;
            var modifiers = HotkeyModifiers.None;
            foreach (var value in shortcut.Modifiers)
            {
                var flag = value switch
                {
                    "control" => HotkeyModifiers.Control,
                    "alt" => HotkeyModifiers.Alt,
                    "shift" => HotkeyModifiers.Shift,
                    "windows" => HotkeyModifiers.Windows,
                    _ => throw new JsonException()
                };
                if ((modifiers & flag) != 0) return null;
                modifiers |= flag;
            }
            bindings.Add(action, new() { Enabled = enabled, Key = key, Modifiers = modifiers });
        }
        return new(bindings);
    }

    internal static SettingsPatch? Parse(string method, JsonElement patch)
    {
        if (patch.ValueKind != JsonValueKind.Object) return null;
        var fields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in patch.EnumerateObject())
        {
            if (field.Value.ValueKind == JsonValueKind.Null || !fields.Add(field.Name)) return null;
        }
        if (fields.Count == 0) return null;
        if (method == SettingsProtocolMethods.Hotkeys) return ParseHotkeys(patch);
        if (method == SettingsProtocolMethods.ResetAppearanceGroup)
        {
            if (fields.Count != 1 || !patch.TryGetProperty("group", out var field) ||
                field.ValueKind != JsonValueKind.String) return null;
            foreach (var group in Enum.GetValues<AppearanceGroup>())
                if (field.ValueEquals(JsonNamingPolicy.CamelCase.ConvertName(group.ToString())))
                    return new ResetAppearanceGroup(group);
            return null;
        }

        SettingsPatch? result = method switch
        {
            SettingsProtocolMethods.General => patch.Deserialize<General>(Strict),
            SettingsProtocolMethods.BoxSurface => patch.Deserialize<BoxSurface>(Strict),
            SettingsProtocolMethods.TitleBar => patch.Deserialize<TitleBar>(Strict),
            SettingsProtocolMethods.Icons => patch.Deserialize<Icons>(Strict),
            SettingsProtocolMethods.DesktopIconLabel => patch.Deserialize<DesktopIconLabel>(Strict),
            SettingsProtocolMethods.IconSkin => patch.Deserialize<IconSkin>(Strict),
            SettingsProtocolMethods.WidgetAppearance => patch.Deserialize<WidgetAppearance>(Strict),
            SettingsProtocolMethods.Backup => patch.Deserialize<Backup>(Strict),
            SettingsProtocolMethods.Updates => patch.Deserialize<Updates>(Strict),
            _ => null
        };
        return result switch
        {
            General p when p.ThemeMode is null or "system" or "light" or "dark" => p,
            Backup p when InRange(p.IntervalHours, 1, 8760) && InRange(p.RetentionDays, 1, 365)
                && (p.Directory is null || Path.IsPathFullyQualified(p.Directory)) => p,
            Updates p when p.CheckOnStartup.HasValue => p,
            WidgetAppearance p when p.CenterThemeMode is null or "system" or "light" or "dark"
                && InRange(p.CornerRadius, 0, 20) && ValidAcrylic(patch, p.Acrylic) => p,
            BoxSurface p when Rgb(p.Background) && Rgb(p.Accent) && Rgb(p.SelectionColor)
                && (p.BorderColor == "auto" || Rgb(p.BorderColor))
                && InRange(p.BackgroundOpacity, 0, 100) && InRange(p.AcrylicBlurStrength, 0, 100)
                && InRange(p.CornerRadius, 0, 20) && InRange(p.BorderWidth, 1, 6)
                && InRange(p.BorderOpacity, 0, 100) => p,
            TitleBar p when InRange(p.Height, 32, 56) && InRange(p.FontSize, 8, 20)
                && Font(p.FontFamily) && (p.Color == "auto" || Rgb(p.Color)) => p,
            Icons p when InRange(p.IconSize, 24, 96) && InRange(p.LabelFontSize, 8, 16)
                && Font(p.LabelFontFamily) && InRange(p.HighlightCornerRadius, 0, 20)
                && InRange(p.HorizontalSpacing, 56, 160) && InRange(p.VerticalSpacing, 56, 180)
                && p.ViewMode is null or "grid" or "list"
                && p.SortMode is null or "manual" or "name" or "type" or "modified" => p,
            DesktopIconLabel p when Font(p.FontFamily) && InRange(p.FontSize, 6, 20)
                && (p.CustomEnabled != false || fields.Count == 1) => p,
            IconSkin p when p.Style is null or "flat" or "gradient"
                && InRange(p.AppSizePercent, AppIconGeometry.MinSize, AppIconGeometry.MaxSize)
                && InRange(p.AppCornerPercent, AppIconGeometry.MinCorner, AppIconGeometry.MaxCorner)
                && Rgb(p.AppPlate) && Rgb(p.FolderPlate) && Rgb(p.BadgeColor) => p,
            _ => null
        };
    }

    private static bool ValidAcrylic(JsonElement patch, WidgetAcrylicSnapshot? value)
    {
        if (value is null) return true;
        var fields = patch.GetProperty("acrylic").EnumerateObject().Select(field => field.Name).ToArray();
        return fields.Length == 4 && fields.Distinct().Count() == 4 && value.Background is not null && Rgb(value.Background)
            && InRange(value.BackgroundOpacity, 0, 100) && InRange(value.BlurStrength, 0, 100);
    }

    private static bool Rgb(string? value) => value is null ||
        (value.Length == 7 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit));

    private static bool Font(string? value) => value is null ||
        (value.Length <= 128 && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl));

    private static bool InRange(double? value, double min, double max) =>
        value is null || value >= min && value <= max;
}
