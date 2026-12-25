using CrabDesk.Core;
using CrabDesk.Runtime;
using Xunit;

namespace CrabDesk.Runtime.Tests;

public sealed class BoxListTests
{
    private static DesktopItemRef Item(string name) => new()
    {
        Key = new DesktopItemKey("path", name), DisplayName = name, ParsingName = name
    };

    [Fact]
    public void CountsOnlyPresentItemsWithAnAssignment()
    {
        var box = new DesktopBox();
        var empty = new DesktopBox();
        var assignments = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase)
        {
            ["path:app"] = box.Id, ["path:notes"] = box.Id, ["path:removed"] = empty.Id
        };
        var counts = SettingsWorkspace.CountAssignedItems([Item("App"), Item("notes"), Item("unassigned")], assignments);
        Assert.Equal(2, SettingsWorkspace.BoxItemCount(box, counts, null));
        Assert.Equal(0, SettingsWorkspace.BoxItemCount(empty, counts, null));
    }

    [Fact]
    public void MappedFolderDistinguishesUnavailableFromEmpty()
    {
        var box = new DesktopBox { MappedFolder = new() { Path = "Projects" } };
        var counts = new Dictionary<Guid, int> { [box.Id] = 3 };
        var folder = new MappedFolderSnapshot("Projects", MappedFolderAvailability.Available, [Item("a")]);
        Assert.Equal(1, SettingsWorkspace.BoxItemCount(box, counts, folder));
        Assert.Equal(0, SettingsWorkspace.BoxItemCount(box, counts, folder with { Items = [] }));
        Assert.Null(SettingsWorkspace.BoxItemCount(box, counts, null));
        Assert.Null(SettingsWorkspace.BoxItemCount(box, counts, folder with { Availability = MappedFolderAvailability.Offline }));
    }
}
