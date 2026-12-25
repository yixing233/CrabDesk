using CrabDesk.Core;
using CrabDesk.Runtime;
using Xunit;

namespace CrabDesk.Runtime.Tests;

public sealed class DesktopIconStartupLayoutTests
{
    [Fact]
    public void ColdStartRefillsTwelveRowSnapshotIntoTenRowsInReadingOrder()
    {
        var items = Enumerable.Range(0, 48)
            .Select(i => new DesktopIconGridItem($"item-{i}", new(i / 12, i % 12)))
            .Reverse().ToArray();

        var result = DesktopIconSurface.ReflowStoredLayout(items, null, new(23, 10));

        Assert.NotNull(result);
        Assert.Equal(48, result.Count);
        for (var i = 0; i < 48; i++)
            Assert.Equal(new DesktopIconGridCell(i / 10, i % 10), result[$"item-{i}"]);
        var saved = result.Select(pair => new DesktopIconGridItem(pair.Key, pair.Value));
        Assert.Null(DesktopIconSurface.ReflowStoredLayout(saved, null, new(23, 10)));
    }

    [Fact]
    public void ColdStartKeepsManualGapsWhenAllCellsStillFit()
    {
        DesktopIconGridItem[] items = [new("first", new(0, 1)), new("last", new(22, 9))];
        Assert.Null(DesktopIconSurface.ReflowStoredLayout(items, null, new(23, 10)));
        Assert.Null(DesktopIconSurface.ReflowStoredLayout(items, new(23, 10), new(23, 10)));
    }

    [Fact]
    public void ColdStartDetectsWidthOverflowAndLiveZoomStillRefills()
    {
        DesktopIconGridItem[] items = [new("first", new(0, 0)), new("second", new(23, 0))];
        var restored = DesktopIconSurface.ReflowStoredLayout(items, null, new(23, 10));
        Assert.NotNull(restored);
        Assert.Equal(new DesktopIconGridCell(0, 1), restored["second"]);
        var zoomed = DesktopIconSurface.ReflowStoredLayout(items, new(24, 10), new(25, 12));
        Assert.NotNull(zoomed);
        Assert.Equal(new DesktopIconGridCell(0, 1), zoomed["second"]);
    }
}
