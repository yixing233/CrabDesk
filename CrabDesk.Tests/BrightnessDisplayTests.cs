using CrabDesk.Core;
using CrabDesk.Native;
using System.Text.Json;

namespace CrabDesk.Tests;

public sealed class BrightnessDisplayTests
{
    [Theory]
    [InlineData(6u, true)]
    [InlineData(11u, true)]
    [InlineData(13u, true)]
    [InlineData(0x80000000u, true)]
    [InlineData(5u, false)]
    [InlineData(10u, false)]
    [InlineData(uint.MaxValue, null)]
    public void DisplayKindUsesTheActiveConnector(uint connector, bool? expected) =>
        Assert.Equal(expected, new ActiveDisplayPaths.Target("path", "panel", connector).IsInternal);

    [Fact]
    public void VoidWmiWriteRequiresPanelConfirmation()
    {
        var readings = new Queue<double?>([100, 97]);
        Assert.True(BrightnessControl.ConfirmWmiWrite(null, 97, readings.Dequeue));
        Assert.Empty(readings);
        Assert.False(BrightnessControl.ConfirmWmiWrite(null, 97, () => 100));
        Assert.False(BrightnessControl.ConfirmWmiWrite(null, 97, () => null));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(0u, true)]
    [InlineData(1u, false)]
    public void ExplicitWmiStatusUsesItsNativeType(object status, bool expected) =>
        Assert.Equal(expected, BrightnessControl.ConfirmWmiWrite(status, 97, () => throw new InvalidOperationException()));

    [Fact]
    public void DisplayRowFitsBetweenSlidersAndAudioOutput()
    {
        var body = WidgetMonitorPresentation.Body(372, 292, 20);
        var row = ControlCenterPresentation.BrightnessDisplayRow(body);
        var sliders = ControlCenterPresentation.SliderArea(body);
        var output = ControlCenterPresentation.OutputRow(ControlCenterPresentation.MediaArea(body));
        Assert.True(row.Y >= sliders.Y + sliders.Height);
        Assert.True(row.Y + row.Height < output.Y);
        Assert.Equal(ControlCenterPresentation.ControlCenterTarget.BrightnessDisplayRow,
            ControlCenterPresentation.TargetAt(body, row.X + 20, row.Y + 10));
    }

    [Theory]
    [InlineData("DISPLAY\\ABC\\1_0", "DISPLAY\\ABC\\1", true)]
    [InlineData("display\\abc\\1", "DISPLAY\\ABC\\1", true)]
    [InlineData("DISPLAY\\ABC\\10_0", "DISPLAY\\ABC\\1", false)]
    [InlineData("DISPLAY\\XYZ\\1_0", "DISPLAY\\ABC\\1", false)]
    public void WmiFallbackMatchesOnlyTheSelectedPanel(string instance, string selected, bool expected) =>
        Assert.Equal(expected, BrightnessControl.InstanceMatches(instance, selected));

    [Fact]
    public void DisplaySelectionSurvivesConfigurationSerialization()
    {
        var widget = new DesktopWidget { Kind = DesktopWidgetKind.ControlCenter, ControlBrightnessDisplayId = @"\\.\DISPLAY2" };
        Assert.Equal(widget.ControlBrightnessDisplayId, JsonSerializer.Deserialize<DesktopWidget>(JsonSerializer.Serialize(widget))!.ControlBrightnessDisplayId);
    }
}
