using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Runtime;

public sealed class SettingsRuntime(
    CrabDeskRuntime runtime,
    Func<SettingsCapabilities> capabilities,
    Action<ApplicationThemeMode> applyWindowTheme) : ISettingsRuntime
{
    public DesktopBox? FirstBox => runtime.State.Boxes.FirstOrDefault();
    public string BackupDirectory => runtime.BackupDirectory;
    public SettingsCapabilities Capabilities => capabilities();
    public DesktopStatusSnapshot DesktopStatus => new(runtime.DesktopConnected, runtime.IsPaused,
        new HotkeyStatusSnapshot(Status(HotkeyAction.ShowDesktop), Status(HotkeyAction.OrganizeDesktop),
            Status(HotkeyAction.WidgetCenter)));

    private string Status(HotkeyAction action) => runtime.GetHotkeyStatus(action) switch
    {
        HotkeyRegistrationStatus.Registered => "registered",
        HotkeyRegistrationStatus.Conflict => "conflict",
        HotkeyRegistrationStatus.Failed => "failed",
        _ => "disabled"
    };

    public Task ReconnectDesktopAsync() => runtime.ReconnectDesktopAsync();
    public void SetPaused(bool paused) => runtime.SetPaused(paused);

    public Task ApplyAsync(SettingsPatch patch)
    {
        switch (patch)
        {
            case SettingsPatch.Hotkeys hotkeys:
                foreach (var (action, binding) in hotkeys.Bindings)
                    runtime.SetHotkey(action, binding.Enabled, binding.Modifiers, binding.Key);
                break;
            case SettingsPatch.Backup backup:
                if (backup.Directory is { } directory) runtime.SetBackupDirectory(directory);
                if (backup.DailyBackup is { } daily) runtime.SetDailyBackup(daily);
                if (backup.IntervalHours is { } hours) runtime.SetBackupIntervalHours(hours);
                if (backup.RetentionDays is { } days) return runtime.SetBackupRetentionDaysAsync(days);
                break;
            case SettingsPatch.Updates updates:
                if (updates.CheckOnStartup is { } check) runtime.SetCheckUpdatesOnStartup(check);
                break;
            case SettingsPatch.General general:
                return ApplyGeneralAsync(general);
            case SettingsPatch.BoxSurface surface:
                ApplySurface(surface);
                break;
            case SettingsPatch.TitleBar title:
                if (title.CompactCollapsed.HasValue || title.ShowCollapsedDetails.HasValue)
                    runtime.SetCollapsedBoxStyle(title.CompactCollapsed, title.ShowCollapsedDetails);
                if (title.Height is { } height) runtime.SetBoxTitleBarHeight(null, height);
                if (title.Color is { } color) runtime.SetBoxTitleColor(null, color == "auto" ? "Auto" : color);
                if (title.FontFamily is { } family) runtime.SetBoxTitleFontFamily(null, family);
                if (title.FontSize is { } size) runtime.SetBoxTitleFontSize(null, size);
                if (title.Bold is { } bold) runtime.SetBoxTitleFontBold(null, bold);
                break;
            case SettingsPatch.Icons icons:
                ApplyIcons(icons);
                break;
            case SettingsPatch.DesktopIconLabel label:
                ApplyLabel(label);
                break;
            case SettingsPatch.IconSkin skin:
                ApplySkin(skin);
                break;
            case SettingsPatch.WidgetAppearance widgets:
                if (widgets.CenterEnabled is { } enabled) runtime.SetWidgetCenterEnabled(enabled);
                if (widgets.CenterThemeMode is { } mode) runtime.SetWidgetCenterThemeMode(SettingsProtocolJson.FromWireThemeMode(mode));
                if (widgets.CornerRadius is { } radius) runtime.SetWidgetCornerRadius(radius);
                if (widgets.Acrylic is { } acrylic)
                {
                    runtime.SetWidgetAcrylicBackground(acrylic.Background);
                    runtime.SetWidgetAcrylicOpacity(acrylic.BackgroundOpacity / 100);
                    runtime.SetWidgetAcrylicBlurStrength(acrylic.BlurStrength);
                    runtime.SetWidgetAcrylicFollowBox(acrylic.FollowBoxAppearance);
                }
                break;
            case SettingsPatch.ResetAppearance:
                runtime.ResetAppearance();
                break;
            case SettingsPatch.ResetAppearanceGroup reset:
                runtime.ResetAppearanceGroup(reset.Group);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(patch));
        }
        return Task.CompletedTask;
    }

    private async Task ApplyGeneralAsync(SettingsPatch.General patch)
    {
        if (patch.StartWithWindows is { } startup) runtime.SetStartWithWindows(startup);
        if (patch.ThemeMode is { } theme)
        {
            var mode = SettingsProtocolJson.FromWireThemeMode(theme);
            runtime.SetThemeMode(mode);
            applyWindowTheme(mode);
        }
        if (patch.ConfirmDeleteBox is { } confirm) runtime.SetConfirmDeleteBox(confirm);
        if (patch.LaunchToTray is { } tray) runtime.SetLaunchToTray(tray);
        if (patch.RefreshAfterRename is { } refresh) runtime.SetRefreshAfterRename(refresh);
        if (patch.AnimationEnabled is { } animation) runtime.SetAnimationEnabled(animation);
        if (patch.ShowSystemItems is { } system) await runtime.SetShowSystemItemsAsync(system);
        if (patch.ShowHiddenFiles is { } hidden) await runtime.SetShowHiddenFilesAsync(hidden);
    }

    private void ApplySurface(SettingsPatch.BoxSurface patch)
    {
        if (patch.Background is { } background) runtime.SetBoxBackground(null, background);
        if (patch.Accent is { } accent) runtime.SetBoxAccent(null, accent);
        if (patch.SelectionColor is { } selection) runtime.SetSelectionColor(selection);
        if (patch.BackgroundOpacity is { } opacity) runtime.SetBoxOpacity(null, opacity / 100);
        if (patch.UseAcrylic is { } acrylic) runtime.SetAcrylicBoxes(acrylic);
        if (patch.AcrylicBlurStrength is { } blur) runtime.SetAcrylicBlurStrength(blur);
        if (patch.CornerRadius is { } radius) runtime.SetCornerRadius(radius);
        if (patch.ShowBorder is { } border) runtime.SetShowBoxBorder(border);
        if (patch.BorderWidth is { } width) runtime.SetBoxBorderWidth(width);
        if (patch.BorderOpacity is { } borderOpacity) runtime.SetBoxBorderOpacity(borderOpacity);
        if (patch.BorderColor is { } color) runtime.SetBoxBorderColor(color == "auto" ? "Auto" : color);
        if (patch.ShowResizeGrip is { } grip) runtime.SetShowResizeGrip(grip);
        if (patch.ShowBoxScrollBar is { } scrollBar) runtime.SetShowBoxScrollBar(scrollBar);
        if (patch.HoverFeedback is { } hover) runtime.SetHoverFeedback(hover);
    }

    private void ApplyIcons(SettingsPatch.Icons patch)
    {
        if (patch.IconSize is { } size) runtime.SetBoxIconSize(null, size);
        if (patch.LabelFontFamily is { } font) runtime.SetBoxLabelFontFamily(null, font);
        if (patch.LabelFontSize is { } labelSize) runtime.SetBoxLabelFontSize(null, labelSize);
        if (patch.ShowItemLabels is { } labels) runtime.SetBoxShowItemLabels(null, labels);
        if (patch.HighlightCornerRadius is { } radius) runtime.SetIconHoverCornerRadius(radius);
        if (patch.HorizontalSpacing.HasValue || patch.VerticalSpacing.HasValue)
        {
            var current = runtime.State.Settings.Appearance;
            runtime.SetIconSpacing(patch.HorizontalSpacing ?? current.IconHorizontalSpacing,
                patch.VerticalSpacing ?? current.IconVerticalSpacing);
        }
        if (patch.ViewMode is { } view) runtime.SetBoxViewMode(null, Enum.Parse<BoxViewMode>(view, true));
        if (patch.SortMode is { } sort) runtime.SetBoxSortMode(null, Enum.Parse<BoxSortMode>(sort, true));
    }

    private void ApplyLabel(SettingsPatch.DesktopIconLabel patch)
    {
        if (patch.CustomEnabled == false)
        {
            runtime.SetIconLabelFontFamily(string.Empty);
            runtime.SetIconLabelFontSize(0);
            return;
        }

        var current = runtime.State.Settings.Appearance;
        if (patch.FontFamily is { } font) runtime.SetIconLabelFontFamily(font);
        else if (string.IsNullOrWhiteSpace(current.IconLabelFontFamily))
            runtime.SetIconLabelFontFamily(BoxAppearance.DefaultFontFamily);
        if (patch.FontSize is { } size) runtime.SetIconLabelFontSize(size);
        else if (current.IconLabelFontSize <= 0) runtime.SetIconLabelFontSize(9);
    }

    private void ApplySkin(SettingsPatch.IconSkin patch)
    {
        if (patch.Enabled is { } enabled) runtime.SetIconSkinEnabled(enabled);
        if (patch.AppSizePercent is not null || patch.AppCornerPercent is not null)
            runtime.SetAppIconGeometry(patch.AppSizePercent, patch.AppCornerPercent);
        if (SettingsProtocolJson.TryParseIconSkinStyle(patch.Style, out var style)) runtime.SetIconSkinStyle(style);
        if (patch.ShowShortcutArrow is { } arrow) runtime.SetShowShortcutArrow(arrow);
        if (patch.AppPlate is not null || patch.FolderPlate is not null)
        {
            var current = runtime.State.Settings.Appearance;
            runtime.SetIconSkinPlates(patch.AppPlate ?? current.IconSkinAppPlate,
                patch.FolderPlate ?? current.IconSkinFolderPlate);
        }
        if (patch.BadgeColor is { } badge) runtime.SetIconSkinBadgeColor(badge);
    }
}
