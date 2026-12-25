using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;
using CrabDesk.Runtime;
using Xunit;

namespace CrabDesk.Runtime.Tests;

public sealed class DesktopVisualTests
{
    [Fact]
    public void CompactBoxInterpolatesWithoutChangingSavedBounds()
    {
        var box = new DesktopBox { Title = "工具", Bounds = new(55, 30, 396, 288) };
        var header = box.Appearance.TitleBarHeight;
        var compact = DesktopBoxForm.CompactWidth(box, header);
        Assert.InRange(compact, 100, 160);
        var titleOnly = DesktopBoxForm.CompactWidth(box, header, showDetails: false);
        Assert.InRange(titleOnly, 80, compact - 1);
        Assert.Equal((396 + titleOnly) / 2, DesktopBoxForm.CompactWidth(box, (288 + header) / 2, false), 6);
        Assert.Equal(396, DesktopBoxForm.CompactWidth(box, 288, false));
        Assert.Equal((396 + compact) / 2, DesktopBoxForm.CompactWidth(box, (288 + header) / 2), 6);
        Assert.Equal(396, DesktopBoxForm.CompactWidth(box, 288));
        box.Title = "文档与参考资料";
        Assert.True(DesktopBoxForm.CompactWidth(box, header) > compact);
        Assert.Equal(new LayoutRect(55, 30, 396, 288), box.Bounds);
        box.Bounds = box.Bounds with { Width = 115 };
        Assert.Equal(115, DesktopBoxForm.CompactWidth(box, header));
    }

    [Fact]
    public void OverlappingTitlesMoveInsideTheirOwnFootprintRegardlessOfFocus()
    {
        var first = new DesktopBox { Title = "AI", ExpandOnHover = true, Bounds = new(914, 0, 396, 288) };
        var second = new DesktopBox { Title = "网络", ExpandOnHover = true, Bounds = new(947, 0, 271, 288) };
        var offsets = new Dictionary<Guid, double>();
        DesktopBoxForm.ArrangeCompactHeaders([second, first], offsets);
        var shift = offsets[second.Id];
        Assert.True(second.Bounds.X + shift >= first.Bounds.X + DesktopBoxForm.CompactWidth(first, 32) + 8);
        Assert.True(shift + DesktopBoxForm.CompactWidth(second, 32) <= second.Bounds.Width);
        DesktopBoxForm.ArrangeCompactHeaders([first, second], offsets);
        Assert.Equal(shift, offsets[second.Id]);
        DesktopBoxForm.ArrangeCompactHeaders([first, second], offsets, showDetails: false);
        Assert.True(offsets[second.Id] < shift);
        Assert.True(second.Bounds.X + offsets[second.Id] >= first.Bounds.X + DesktopBoxForm.CompactWidth(first, 32, false) + 8);
        Assert.Equal(947, second.Bounds.X);
    }

    [Fact]
    public void FullWidthPreferenceIsExposedInAppearance()
    {
        var settings = new AppSettings();
        Assert.True(SettingsSnapshot.Capture(settings).Appearance.TitleBar.CompactCollapsed);
        settings.Appearance.CompactCollapsedBoxes = false;
        Assert.False(SettingsSnapshot.Capture(settings).Appearance.TitleBar.CompactCollapsed);
    }

    [Theory]
    [InlineData(WidgetColorTheme.Light)]
    [InlineData(WidgetColorTheme.Dark)]
    public void TransparentWidgetsSkipDesktopBackdropAndKeepSolidCenter(WidgetColorTheme theme)
    {
        var widget = new DesktopWidget { Kind = DesktopWidgetKind.Calendar,
            ColorTheme = theme, BackgroundMaterial = WidgetBackgroundMaterial.Transparent };
        WidgetAppearance.Normalize(widget);
        Assert.False(DesktopWidgets.HasBackground(widget));
        Assert.False(WidgetAppearance.UsesAcrylic(widget, true));
        var desktop = WidgetAppearance.Resolve(widget, new(), true);
        Assert.Equal(0, desktop.Opacity);
        Assert.False(desktop.Acrylic);
        var center = WidgetAppearance.Resolve(widget, new(), true, forceSolid: true);
        Assert.Equal(1, center.Opacity);
        Assert.Equal(desktop.Background, center.Background);
    }

    [Fact]
    public void MotionClampsAndRemainsMonotonicAtHighRefreshRates()
    {
        foreach (var curve in new Func<double, double>[] { DesktopMotion.Open, DesktopMotion.Close, DesktopMotion.Popup, DesktopMotion.Feedback })
        {
            Assert.Equal(0, curve(-1));
            Assert.Equal(1, curve(2));
            var last = 0d;
            for (var frame = 0; frame <= 144; frame++)
            {
                var value = curve(frame / 144d);
                Assert.InRange(value, last, 1);
                last = value;
            }
        }
        Assert.Equal(.5, DesktopMotion.Close(.35), 6);
        Assert.Equal(.875, DesktopMotion.Open(.3425), 6);
    }
}
