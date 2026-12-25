using CrabDesk.Core;
using Xunit;
using Destination = CrabDesk.Runtime.SettingsOrganization.Destination;

namespace CrabDesk.Runtime.Tests;

public sealed class OrganizationDestinationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public void RuleAndPreviewReflectTheActualTabAssignment(bool? explicitTarget)
    {
        var tab = new DesktopBoxTab { Title = " 图片 " };
        var box = new DesktopBox { Title = "组合盒子", ManualTabs = [tab] };
        var rule = new OrganizationRule { Title = "图片", TargetBoxId = box.Id, TargetBoxIsExplicit = explicitTarget };
        var state = new CrabDeskState { Boxes = [box], OrganizationRules = [rule] };
        var item = new DesktopItemRef
        {
            Key = new DesktopItemKey("test", "photo.png"), DisplayName = "photo.png",
            ParsingName = "photo.png", Kind = DesktopItemKind.File
        };
        var engine = new OrganizationRuleEngine();
        var expected = explicitTarget == true
            ? new Destination(box.Id, box.Title, null, null)
            : new Destination(box.Id, box.Title, tab.Id, "图片");

        Assert.Equal(expected, Destination.ForRule(state, rule));
        var decision = Assert.Single(engine.Preview(state, [item]));
        Assert.Equal(expected, Destination.ForDecision(state, decision));
        Assert.Equal(1, engine.Apply(state, [item]).Assigned);
        Assert.Equal(expected.BoxId, state.Assignments[item.Key.ToString()]);
        Assert.Equal(expected.TabId, box.ItemTabAssignments.TryGetValue(item.Key.ToString(), out var id) ? id : (Guid?)null);
    }

    [Fact]
    public void AutomaticRuleFollowsTheChildInsteadOfTheStaleParentId()
    {
        var tab = new DesktopBoxTab { Title = "压缩" };
        var box = new DesktopBox { Title = "资料", ManualTabs = [tab] };
        var state = new CrabDeskState { Boxes = [box] };
        var rule = new OrganizationRule { Title = "压缩", TargetBoxId = Guid.NewGuid() };

        Assert.Equal(new Destination(box.Id, box.Title, tab.Id, tab.Title), Destination.ForRule(state, rule));
        tab.Title = "归档";
        Assert.Null(Destination.ForRule(state, rule));
    }
}
