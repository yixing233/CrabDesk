using System.Text.Json.Serialization;

namespace CrabDesk.Core.SettingsProtocol;

public sealed record GeneralSettingsSnapshot(
    string ThemeMode, bool LaunchToTray, string WindowBackdrop, bool StartWithWindows,
    bool ConfirmDeleteBox, bool ShowSystemItems, bool ShowHiddenFiles, bool RefreshAfterRename,
    bool AnimationEnabled);

public sealed record BoxSurfaceSnapshot(
    string Background, string Accent, string SelectionColor, double BackgroundOpacity,
    bool UseAcrylic, double AcrylicBlurStrength, double CornerRadius, bool ShowBorder,
    double BorderWidth, double BorderOpacity, string BorderColor, bool ShowResizeGrip,
    bool ShowBoxScrollBar, bool HoverFeedback);

public sealed record TitleBarSnapshot(double Height, string Color, string FontFamily, double FontSize, bool Bold,
    bool CompactCollapsed = true, bool ShowCollapsedDetails = true);

public sealed record IconsSnapshot(
    double IconSize, string LabelFontFamily, double LabelFontSize, bool ShowItemLabels,
    double HighlightCornerRadius, double HorizontalSpacing, double VerticalSpacing,
    string ViewMode, string SortMode);

public sealed record DesktopIconLabelSnapshot(bool CustomEnabled, string FontFamily, double FontSize);

public sealed record IconSkinSnapshot(
    bool Enabled, string Style, bool ShowShortcutArrow, string AppPlate, string FolderPlate, string BadgeColor,
    int AppSizePercent, int AppCornerPercent);

public sealed record AppearanceSettingsSnapshot(
    BoxSurfaceSnapshot BoxSurface, TitleBarSnapshot TitleBar, IconsSnapshot Icons,
    DesktopIconLabelSnapshot DesktopIconLabel, IconSkinSnapshot IconSkin)
{
    // The first v1 client reads these three properties directly.
    public bool IconSkinEnabled => IconSkin.Enabled;
    public string IconSkinStyle => IconSkin.Style;
    public bool ShowShortcutArrow => IconSkin.ShowShortcutArrow;
}

public sealed record WidgetAcrylicSnapshot(bool FollowBoxAppearance, string Background, double BackgroundOpacity, double BlurStrength);

public sealed record WidgetAppearanceSnapshot(bool CenterEnabled, string CenterThemeMode, double CornerRadius, WidgetAcrylicSnapshot Acrylic);

public sealed record ShortcutSnapshot(bool Enabled, [property: JsonIgnore] HotkeyModifiers Flags, string Key)
{
    public IEnumerable<string> Modifiers
    {
        get
        {
            if (Flags.HasFlag(HotkeyModifiers.Control)) yield return "control";
            if (Flags.HasFlag(HotkeyModifiers.Alt)) yield return "alt";
            if (Flags.HasFlag(HotkeyModifiers.Shift)) yield return "shift";
            if (Flags.HasFlag(HotkeyModifiers.Windows)) yield return "windows";
        }
    }

    public static ShortcutSnapshot Capture(HotkeyBinding binding) =>
        new(binding.Enabled, binding.Modifiers, binding.Key.ToString());
}

public sealed record HotkeysSnapshot(ShortcutSnapshot ShowDesktop, ShortcutSnapshot OrganizeDesktop,
    ShortcutSnapshot WidgetCenter, bool WidgetCenterAvailable);
public sealed record BackupSettingsSnapshot(bool DailyBackup, int IntervalHours, int RetentionDays, string Directory);
public sealed record UpdateSettingsSnapshot(bool CheckOnStartup);

public sealed record SettingsSnapshot(long Revision, GeneralSettingsSnapshot General, AppearanceSettingsSnapshot Appearance,
    WidgetAppearanceSnapshot WidgetAppearance, HotkeysSnapshot Hotkeys, BackupSettingsSnapshot Backup, UpdateSettingsSnapshot Updates)
{
    public string? SessionId { get; init; }

    public static SettingsSnapshot Capture(AppSettings settings, DesktopBox? firstBox = null, string? backupDirectory = null)
    {
        var global = settings.Appearance;
        var behavior = settings.DesktopBehavior;
        var box = firstBox?.Appearance ?? settings.DefaultBoxAppearance;
        var backdrop = settings.WindowBackdrop switch
        {
            "Acrylic" => "acrylic",
            "MicaAlt" => "micaAlt",
            _ => "mica"
        };
        var general = new GeneralSettingsSnapshot(
            SettingsProtocolJson.ToWireThemeMode(settings.ThemeMode), behavior.LaunchToTray, backdrop,
            settings.StartWithWindows, settings.ConfirmDeleteBox, settings.ShowSystemItems,
            settings.ShowHiddenFiles, behavior.RefreshAfterRename, global.AnimationEnabled);

        var surface = new BoxSurfaceSnapshot(
            Color(box.Background), Color(box.Accent), Color(global.SelectionColor),
            box.ResolveBackgroundOpacity(global.UseAcrylicBoxes) * 100, global.UseAcrylicBoxes,
            global.AcrylicBlurStrength, global.CornerRadius, global.ShowBorder, global.BorderWidth,
            global.BorderOpacity, Color(global.BorderColor), global.ShowResizeGrip,
            global.ShowBoxScrollBar, global.HoverFeedback);
        var title = new TitleBarSnapshot(box.TitleBarHeight, Color(box.TitleColor),
            box.TitleFontFamily, box.TitleFontSize, box.TitleFontBold, global.CompactCollapsedBoxes,
            global.ShowCollapsedDetails);
        var icons = new IconsSnapshot(
            box.IconSize, box.LabelFontFamily, box.LabelFontSize, box.ShowItemLabels,
            global.IconHoverCornerRadius, global.IconHorizontalSpacing, global.IconVerticalSpacing,
            firstBox?.ViewMode == BoxViewMode.List ? "list" : "grid",
            firstBox?.SortMode switch
            {
                BoxSortMode.Manual => "manual",
                BoxSortMode.Type => "type",
                BoxSortMode.Modified => "modified",
                _ => "name"
            });
        var custom = !string.IsNullOrWhiteSpace(global.IconLabelFontFamily) && global.IconLabelFontSize > 0;
        var label = new DesktopIconLabelSnapshot(custom,
            custom ? global.IconLabelFontFamily : BoxAppearance.DefaultFontFamily,
            custom ? global.IconLabelFontSize : 9);
        var skin = new IconSkinSnapshot(global.IconSkinEnabled,
            SettingsProtocolJson.ToWireIconSkinStyle(global.IconSkinStyle), global.ShowShortcutArrow,
            global.IconSkinAppPlate, global.IconSkinFolderPlate, global.IconSkinBadgeColor,
            global.AppIconSizePercent, global.AppIconCornerPercent);
        var acrylic = global.WidgetAcrylic;
        var widgets = new WidgetAppearanceSnapshot(settings.WidgetCenter.Enabled,
            SettingsProtocolJson.ToWireThemeMode(settings.WidgetCenter.ThemeMode), global.ResolveWidgetCornerRadius(),
            new(acrylic.FollowBoxAppearance, Color(acrylic.Background), acrylic.BackgroundOpacity * 100, acrylic.BlurStrength));
        var keys = settings.Hotkeys;
        var shortcuts = new HotkeysSnapshot(ShortcutSnapshot.Capture(keys.ShowDesktop),
            ShortcutSnapshot.Capture(keys.OrganizeDesktop), ShortcutSnapshot.Capture(keys.WidgetCenter), settings.WidgetCenter.Enabled);
        var backup = settings.Backup;
        return new SettingsSnapshot(0, general, new AppearanceSettingsSnapshot(surface, title, icons, label, skin), widgets,
            shortcuts, new(backup.DailyBackup, backup.IntervalHours, backup.RetentionDays, backupDirectory ?? backup.BackupDirectory),
            new(settings.Updates.CheckOnStartup));
    }

    // The UI edits RGB and opacity separately. Legacy colors use #AARRGGBB.
    private static string Color(string value) => value switch
    {
        "Auto" => "auto",
        { Length: 9 } when value[0] == '#' => "#" + value[3..],
        _ => value
    };
}
