using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;
using Xunit;

namespace CrabDesk.Tests;

public class AppearanceDefaultsTests
{
    [Fact]
    public void ResettingPlatesKeepsShortcutArrowsLabelsAndOtherSurfaces()
    {
        var settings = new AppSettings();
        var style = settings.Appearance;
        style.IconSkinEnabled = true;
        style.AppIconSizePercent = 78;
        style.ShowShortcutArrow = false;
        style.IconSkinBadgeColor = "#123456";
        style.IconLabelFontSize = 13;
        style.AnimationEnabled = false;
        AppearanceDefaults.Restore(settings, [], AppearanceGroup.IconStyle);
        Assert.False(style.IconSkinEnabled);
        Assert.Equal(AppIconGeometry.DefaultSize, style.AppIconSizePercent);
        Assert.False(style.ShowShortcutArrow);
        Assert.Equal("#123456", style.IconSkinBadgeColor);
        Assert.Equal(13, style.IconLabelFontSize);
        Assert.False(style.AnimationEnabled);
    }

    [Fact]
    public void BackgroundRestoresInheritedOpacityWithoutReplacingPerBoxOverrides()
    {
        var settings = new AppSettings();
        var boxes = new[] { new DesktopBox(), new DesktopBox() };
        var targets = boxes.Select(box => box.Appearance).Append(settings.DefaultBoxAppearance).ToArray();
        for (var i = 0; i < targets.Length; i++)
        {
            targets[i].TitleFontSize = 12 + i;
            targets[i].BackgroundOpacity = 0.42;
            targets[i].Opacity = 0.42;
        }
        AppearanceDefaults.Restore(settings, boxes, AppearanceGroup.BoxBackground);
        for (var i = 0; i < targets.Length; i++)
        {
            Assert.Equal(12 + i, targets[i].TitleFontSize);
            Assert.Null(targets[i].BackgroundOpacity);
            Assert.Equal(new BoxAppearance().ResolveBackgroundOpacity(true), targets[i].ResolveBackgroundOpacity(true));
        }
    }

    [Fact]
    public void WidgetResetRestoresInheritanceAndPreservesCenterAndBoxSettings()
    {
        var settings = new AppSettings();
        settings.WidgetCenter.Enabled = false;
        settings.Appearance.CornerRadius = 17;
        settings.Appearance.WidgetCornerRadius = 2;
        settings.Appearance.WidgetAcrylic.FollowBoxAppearance = false;
        AppearanceDefaults.Restore(settings, [], AppearanceGroup.WidgetCorners);
        Assert.Equal(17, settings.Appearance.ResolveWidgetCornerRadius());
        Assert.False(settings.Appearance.WidgetAcrylic.FollowBoxAppearance);
        AppearanceDefaults.Restore(settings, [], AppearanceGroup.WidgetAcrylic);
        Assert.True(settings.Appearance.WidgetAcrylic.FollowBoxAppearance);
        Assert.False(settings.WidgetCenter.Enabled);
    }
}
