using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;
using NSubstitute;
using THWTicketApp.Shared.Models;
using THWTicketApp.Shared.Models.Responses;
using THWTicketApp.Shared.Services;
using THWTicketApp.Web.Pages;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Pages;

// Approval board for group transfers (#group-transfer-approval).
public class ApprovalsTests : BunitContext, IAsyncLifetime
{
    private readonly ITrueDeskApiService _api = Substitute.For<ITrueDeskApiService>();
    private readonly AppStateService _appState = new();

    public ApprovalsTests()
    {
        _api.SupportsGroupTransfers.Returns(true);
        _api.CurrentUserId.Returns("me");
        _api.GetPendingTransferCountAsync().Returns(1);

        var jsRuntime = Substitute.For<IJSRuntime>();
        var localStorage = new LocalStorageService(jsRuntime);

        Services.AddMudServices();
        Services.AddSingleton(_api);
        Services.AddSingleton(localStorage);
        Services.AddSingleton(new LocalizationService(localStorage));
        Services.AddSingleton(_appState);
        Services.AddSingleton(new AppSettings { ApiBaseUrl = "https://host.test/api/v2" });
        Services.AddSingleton(sp => new RealtimeService(jsRuntime, sp.GetRequiredService<AppSettings>(), localStorage, _api));
        Services.AddScoped<GroupTransferService>();

        JSInterop.Mode = JSRuntimeMode.Loose;
        Render<MudBlazor.MudPopoverProvider>();
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    private static GroupTransferRequest Request(string id, bool canDecide = false, bool canWithdraw = false, int denials = 0) => new()
    {
        Id = id,
        StatusRaw = "pending",
        Reason = "Zuständigkeit",
        Ticket = new TransferTicketRef { Id = "t-" + id, Uid = 1001, Subject = "Pumpe" },
        FromGroup = new TransferGroupRef { Id = "g1", Name = "B-Zug" },
        ToGroup = new TransferGroupRef { Id = "g2", Name = "Stab" },
        RequestedBy = new TransferUserRef { Id = "u1", Username = "anna" },
        CreatedAt = DateTime.UtcNow.AddDays(-1),
        CanDecide = canDecide,
        CanWithdraw = canWithdraw,
        PreviousDenials = Enumerable.Range(0, denials)
            .Select(i => new TransferDenial { Id = "d" + i, DecisionComment = "Nein " + i, DecidedBy = new TransferUserRef { Username = "bob" } })
            .ToList()
    };

    private void SetupBox(string box, params GroupTransferRequest[] items) =>
        _api.GetTransferRequestsAsync(box, Arg.Any<GroupTransferStatus?>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(new GetTransferRequestsResponse { Success = true, TransferRequests = items.ToList(), Count = items.Length });

    [Fact]
    public void V1_showsUnsupportedHint_andLoadsNothing()
    {
        _api.SupportsGroupTransfers.Returns(false);

        var cut = Render<Approvals>();

        Assert.NotNull(cut.Find("[data-testid=approvals-v1]"));
        _api.DidNotReceive().GetTransferRequestsAsync(Arg.Any<string>(), Arg.Any<GroupTransferStatus?>(), Arg.Any<int>(), Arg.Any<int>());
    }

    [Fact]
    public void Incoming_showsDecisionButtons_andPreviousDenials()
    {
        SetupBox("incoming", Request("r1", canDecide: true, denials: 2), Request("r2"));

        var cut = Render<Approvals>();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=transfer-card]").Count));
        Assert.Single(cut.FindAll("[data-testid=transfer-approve]"));
        Assert.Single(cut.FindAll("[data-testid=transfer-deny]"));
        Assert.Empty(cut.FindAll("[data-testid=transfer-withdraw]"));
        Assert.Contains("2", cut.Find("[data-testid=transfer-previous-denials]").TextContent);
        _api.Received().GetTransferRequestsAsync("incoming", GroupTransferStatus.Pending, Arg.Any<int>(), Arg.Any<int>());
    }

    [Fact]
    public void Offline_disablesDecisionButtons_andShowsHint()
    {
        // Offline the list comes from the localStorage cache (empty here),
        // so render a card via the online path first, then go offline.
        SetupBox("incoming", Request("r1", canDecide: true));
        var cut = Render<Approvals>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=transfer-approve]")));

        _appState.IsOnline = false;
        _appState.NotifyStateChanged();

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("[data-testid=approvals-offline]"));
            Assert.True(cut.Find("[data-testid=transfer-approve]").HasAttribute("disabled"));
            Assert.True(cut.Find("[data-testid=transfer-deny]").HasAttribute("disabled"));
        });
    }

    [Fact]
    public void Outgoing_showsWithdrawOnlyWhenAllowed()
    {
        SetupBox("incoming");
        SetupBox("outgoing", Request("r1", canWithdraw: true), Request("r2", canWithdraw: false));
        var cut = Render<Approvals>();

        cut.FindAll(".mud-tab")[1].Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll("[data-testid=transfer-card]").Count);
            Assert.Single(cut.FindAll("[data-testid=transfer-withdraw]"));
            Assert.Empty(cut.FindAll("[data-testid=transfer-approve]"));
        });
    }
}
