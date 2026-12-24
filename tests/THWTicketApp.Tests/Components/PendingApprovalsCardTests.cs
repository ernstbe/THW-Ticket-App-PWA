using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;
using NSubstitute;
using THWTicketApp.Web.Components;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Components;

// Dashboard hint for incoming transfer requests (#group-transfer-approval).
public class PendingApprovalsCardTests : BunitContext, IAsyncLifetime
{
    private readonly AppStateService _state = new();

    public PendingApprovalsCardTests()
    {
        Services.AddMudServices();
        Services.AddSingleton(_state);
        Services.AddSingleton(new LocalizationService(new LocalStorageService(Substitute.For<IJSRuntime>())));
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    [Fact]
    public void HiddenAtZero_andAppearsWhenTheCounterChanges()
    {
        var card = Render<PendingApprovalsCard>();
        Assert.Empty(card.FindAll("[data-testid=pending-approvals]"));

        _state.PendingTransferCount = 3;
        _state.NotifyStateChanged();

        card.WaitForAssertion(() =>
        {
            var text = card.Find("[data-testid=pending-approvals]").TextContent;
            Assert.Contains("3", text);
            Assert.Contains("Tickets warten auf Freigabe", text);
        });
    }

    [Fact]
    public void One_usesSingular_andClickOpensTheBoard()
    {
        _state.PendingTransferCount = 1;
        var card = Render<PendingApprovalsCard>();
        Assert.Contains("Ticket wartet auf Freigabe", card.Markup);

        card.Find("[data-testid=pending-approvals]").Click();

        Assert.EndsWith("/approvals", Services.GetRequiredService<NavigationManager>().Uri);
    }
}
