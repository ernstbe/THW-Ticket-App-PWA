using THWTicketApp.Shared.Helpers;
using THWTicketApp.Shared.Models;

namespace THWTicketApp.Tests.Helpers;

public class GroupMembershipHelperTests
{
    private static readonly string[] Own = ["g-own", "g-private"];

    [Fact]
    public void IsOwnGroup_matchesOnlyListedIds()
    {
        Assert.True(GroupMembershipHelper.IsOwnGroup("g-own", Own));
        Assert.False(GroupMembershipHelper.IsOwnGroup("g-foreign", Own));
        Assert.False(GroupMembershipHelper.IsOwnGroup(null, Own));
        Assert.False(GroupMembershipHelper.IsOwnGroup("g-own", null));
    }

    [Fact]
    public void RequiresTransferRequest_foreignGroupForNonAdmin_true()
    {
        Assert.True(GroupMembershipHelper.RequiresTransferRequest(true, false, "g-own", "g-foreign", Own));
    }

    [Theory]
    [InlineData(false, false, "g-foreign")] // v1: feature hidden
    [InlineData(true, true, "g-foreign")]   // admin moves directly
    [InlineData(true, false, "g-private")]  // own group
    [InlineData(true, false, "g-own")]      // no-op move
    [InlineData(true, false, "")]           // no target
    public void RequiresTransferRequest_directCases_false(bool supported, bool isAdmin, string target)
    {
        Assert.False(GroupMembershipHelper.RequiresTransferRequest(supported, isAdmin, "g-own", target, Own));
    }

    [Fact]
    public void RequiresTransferRequest_unknownOwnGroups_letsServerDecide()
    {
        Assert.False(GroupMembershipHelper.RequiresTransferRequest(true, false, "g-own", "g-foreign", null));
    }

    [Fact]
    public void FilterCreateable_nonAdmin_keepsOwnGroupsOnly()
    {
        var groups = new List<Group> { new() { Id = "g-own", Name = "A" }, new() { Id = "g-foreign", Name = "B" } };
        var filtered = GroupMembershipHelper.FilterCreateable(groups, g => g.Id, true, false, Own);
        Assert.Equal(["g-own"], filtered.Select(g => g.Id));
    }

    [Fact]
    public void FilterCreateable_adminOrV1OrUnknown_keepsAll()
    {
        var groups = new List<Group> { new() { Id = "g-own" }, new() { Id = "g-foreign" } };
        Assert.Equal(2, GroupMembershipHelper.FilterCreateable(groups, g => g.Id, true, true, Own).Count);
        Assert.Equal(2, GroupMembershipHelper.FilterCreateable(groups, g => g.Id, false, false, Own).Count);
        Assert.Equal(2, GroupMembershipHelper.FilterCreateable(groups, g => g.Id, true, false, null).Count);
    }

    [Fact]
    public void IsOverdue_afterFourteenDays()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(GroupMembershipHelper.IsOverdue(now.AddDays(-14), now));
        Assert.False(GroupMembershipHelper.IsOverdue(now.AddDays(-13), now));
        Assert.False(GroupMembershipHelper.IsOverdue(DateTime.MinValue, now));
    }

    [Theory]
    [InlineData("pending", GroupTransferStatus.Pending)]
    [InlineData("APPROVED", GroupTransferStatus.Approved)]
    [InlineData("denied", GroupTransferStatus.Denied)]
    [InlineData("withdrawn", GroupTransferStatus.Withdrawn)]
    [InlineData("weird", GroupTransferStatus.Unknown)]
    [InlineData(null, GroupTransferStatus.Unknown)]
    public void ParseStatus_mapsServerValues(string? raw, GroupTransferStatus expected)
    {
        Assert.Equal(expected, GroupTransferRequest.ParseStatus(raw));
    }
}
