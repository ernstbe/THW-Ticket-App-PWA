using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;
using NSubstitute;
using THWTicketApp.Shared.Models;
using THWTicketApp.Shared.Services;
using THWTicketApp.Web.Components;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Components;

// Foreign ticket as seen by the approver of its pending transfer
// (#group-transfer-approval): content and decision, but nothing to edit.
public class ReadOnlyTicketViewTests : BunitContext, IAsyncLifetime
{
    public ReadOnlyTicketViewTests()
    {
        Services.AddMudServices();
        Services.AddSingleton(new AppStateService());
        Services.AddSingleton(Substitute.For<ITrueDeskApiService>());
        Services.AddSingleton(new LocalizationService(new LocalStorageService(Substitute.For<IJSRuntime>())));
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    [Fact]
    public void ShowsContentAndDecisionButtons_butNoEditors()
    {
        var approved = false;
        var ticket = new Ticket
        {
            Uid = 7,
            Subject = "Funkgerät",
            Issue = "Geht nicht an",
            Comments = [new Comment { Text = "Akku geprüft" }]
        };

        var view = Render<ReadOnlyTicketView>(p => p
            .Add(x => x.Ticket, ticket)
            .Add(x => x.Transfer, new GroupTransferRequest { Reason = "Bitte Technik", CanDecide = true })
            .Add(x => x.OnApprove, () => { approved = true; }));

        Assert.Contains("Funkgerät", view.Markup);
        Assert.Contains("Geht nicht an", view.Markup);
        Assert.Contains("Akku geprüft", view.Markup);
        Assert.Contains("Bitte Technik", view.Markup);
        Assert.Empty(view.FindAll("input, textarea"));
        Assert.Equal(3, view.FindAll("button").Count); // back, approve, deny

        view.Find("[data-testid=read-only-approve]").Click();
        Assert.True(approved);
    }

    [Fact]
    public void WithoutDecisionRight_showsNoButtons()
    {
        var view = Render<ReadOnlyTicketView>(p => p
            .Add(x => x.Ticket, new Ticket { Uid = 7 })
            .Add(x => x.Transfer, new GroupTransferRequest { CanDecide = false }));
        Assert.Empty(view.FindAll("[data-testid=read-only-approve]"));
    }
}
