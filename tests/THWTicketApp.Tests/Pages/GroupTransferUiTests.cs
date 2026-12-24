using THWTicketApp.Web.Pages;

namespace THWTicketApp.Tests.Pages;

public class GroupTransferUiTests
{
    [Theory]
    [InlineData("transfer:requested", true)]
    [InlineData("transfer:reminder", true)]
    [InlineData("transfer:approved", false)]
    [InlineData("transfer:denied", false)]
    [InlineData(null, false)]
    public void Notifications_OpensApprovalBoard_onlyForApproverKinds(string? kind, bool expected)
    {
        Assert.Equal(expected, Notifications.OpensApprovalBoard(kind));
    }
}
