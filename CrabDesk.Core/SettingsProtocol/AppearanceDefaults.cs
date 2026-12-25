namespace CrabDesk.Core.SettingsProtocol;

public enum AppearanceGroup
{
    IconStyle, ShortcutArrow, Highlight, DesktopLabels,
    BoxBackground, BoxBorder, TitleLayout, TitleText, BoxView, BoxGrid, BoxLabels, BoxInteraction, BoxConfirmation,
    WidgetTheme, WidgetCorners, WidgetAcrylic
}

public static class AppearanceDefaults
{
    // A single UI group can span several protocol sections. Restore model values
    // directly so inherited defaults (such as opacity) stay inherited.
    public static void Restore(AppSettings settings, IEnumerable<DesktopBox> boxes, AppearanceGroup group)
    {
        var current = settings.Appearance;
        var defaults = new GlobalAppearanceSettings();
        var box = new BoxAppearance();
        var targets = boxes.Select(item => item.Appearance).Prepend(settings.DefaultBoxAppearance);
        switch (group)
        {
            case AppearanceGroup.IconStyle:
                current.IconSkinEnabled = defaults.IconSkinEnabled;
                current.IconSkinStyle = defaults.IconSkinStyle;
                current.IconSkinAppPlate = defaults.IconSkinAppPlate;
                current.IconSkinFolderPlate = defaults.IconSkinFolderPlate;
                current.AppIconSizePercent = defaults.AppIconSizePercent;
                current.AppIconCornerPercent = defaults.AppIconCornerPercent;
                break;
            case AppearanceGroup.ShortcutArrow:
                current.ShowShortcutArrow = defaults.ShowShortcutArrow;
                current.IconSkinBadgeColor = defaults.IconSkinBadgeColor;
                break;
            case AppearanceGroup.Highlight:
                current.SelectionColor = defaults.SelectionColor;
                current.IconHoverCornerRadius = defaults.IconHoverCornerRadius;
                break;
            case AppearanceGroup.DesktopLabels:
                current.IconLabelFontFamily = defaults.IconLabelFontFamily;
                current.IconLabelFontSize = defaults.IconLabelFontSize;
                break;
            case AppearanceGroup.BoxBackground:
                current.UseAcrylicBoxes = defaults.UseAcrylicBoxes;
                current.AcrylicBlurStrength = defaults.AcrylicBlurStrength;
                foreach (var target in targets)
                {
                    target.Background = box.Background;
                    target.Opacity = box.Opacity;
                    target.BackgroundOpacity = box.BackgroundOpacity;
                }
                break;
            case AppearanceGroup.BoxBorder:
                current.CornerRadius = defaults.CornerRadius;
                current.ShowBorder = defaults.ShowBorder;
                current.BorderWidth = defaults.BorderWidth;
                current.BorderOpacity = defaults.BorderOpacity;
                current.BorderColor = defaults.BorderColor;
                break;
            case AppearanceGroup.TitleLayout:
                current.CompactCollapsedBoxes = defaults.CompactCollapsedBoxes;
                current.ShowCollapsedDetails = defaults.ShowCollapsedDetails;
                foreach (var target in targets) target.TitleBarHeight = box.TitleBarHeight;
                break;
            case AppearanceGroup.TitleText:
                foreach (var target in targets)
                {
                    target.TitleColor = box.TitleColor;
                    target.TitleFontFamily = box.TitleFontFamily;
                    target.TitleFontSize = box.TitleFontSize;
                    target.TitleFontBold = box.TitleFontBold;
                }
                break;
            case AppearanceGroup.BoxView:
                var original = new DesktopBox();
                foreach (var item in boxes)
                {
                    item.ViewMode = original.ViewMode;
                    item.SortMode = original.SortMode;
                }
                break;
            case AppearanceGroup.BoxGrid:
                current.IconHorizontalSpacing = defaults.IconHorizontalSpacing;
                current.IconVerticalSpacing = defaults.IconVerticalSpacing;
                foreach (var target in targets) target.IconSize = box.IconSize;
                break;
            case AppearanceGroup.BoxLabels:
                foreach (var target in targets)
                {
                    target.ShowItemLabels = box.ShowItemLabels;
                    target.LabelFontFamily = box.LabelFontFamily;
                    target.LabelFontSize = box.LabelFontSize;
                }
                break;
            case AppearanceGroup.BoxInteraction:
                current.HoverFeedback = defaults.HoverFeedback;
                current.ShowResizeGrip = defaults.ShowResizeGrip;
                current.ShowBoxScrollBar = defaults.ShowBoxScrollBar;
                break;
            case AppearanceGroup.BoxConfirmation:
                settings.ConfirmDeleteBox = new AppSettings().ConfirmDeleteBox;
                break;
            case AppearanceGroup.WidgetTheme:
                settings.WidgetCenter.ThemeMode = new WidgetCenterSettings().ThemeMode;
                break;
            case AppearanceGroup.WidgetCorners:
                current.WidgetCornerRadius = defaults.WidgetCornerRadius;
                break;
            case AppearanceGroup.WidgetAcrylic:
                current.WidgetAcrylic = defaults.WidgetAcrylic;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(group));
        }
    }
}
