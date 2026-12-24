using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using THWTicketApp.Shared.Services;
using THWTicketApp.Web.Components;
using THWTicketApp.Web.Pages;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Pages;

// Reports are for admins only.
public class ReportsAdminOnlyTests : BunitContext, IAsyncLifetime
{
    private readonly ITrueDeskApiService _api = Substitute.For<ITrueDeskApiService>();

    public ReportsAdminOnlyTests()
    {
        Services.AddMudServices();
        Services.AddSingleton(_api);
        Services.AddSingleton(new LocalizationService(new LocalStorageService(Substitute.For<IJSRuntime>())));
        JSInterop.Mode = JSRuntimeMode.Loose;
        _api.GetTicketsAsync().Returns("{\"tickets\":[]}");
        _api.GetGroupsAsync().Returns("{\"groups\":[]}");
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsPage_onlyLoadsForAdmins(bool isAdmin)
    {
        _api.IsCurrentUserAdminAsync().Returns(isAdmin);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("reports");
        Render<MudPopoverProvider>();

        var page = Render<Reports>();

        Assert.Equal(isAdmin, page.Markup.Contains("Berichte"));
        Assert.Equal(isAdmin, nav.Uri.EndsWith("/reports"));
        await _api.Received(isAdmin ? 1 : 0).GetTicketsAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AdminOnly_showsContentOnlyToAdmins(bool isAdmin)
    {
        _api.IsCurrentUserAdminAsync().Returns(isAdmin);
        var view = Render<AdminOnly>(p => p.AddChildContent("<b>geheim</b>"));
        Assert.Equal(isAdmin, view.Markup.Contains("geheim"));
    }
}
