using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using THWTicketApp.Web.Components;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Components;

// Deny requires a comment (#group-transfer-approval): the server answers 400
// otherwise, so the dialog must not submit without one.
public class DenyTransferDialogTests : BunitContext, IAsyncLifetime
{
    public DenyTransferDialogTests()
    {
        var localStorage = new LocalStorageService(Substitute.For<IJSRuntime>());
        Services.AddMudServices();
        Services.AddSingleton(new LocalizationService(localStorage));
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    [Fact]
    public async Task ConfirmDisabledUntilCommentEntered_thenReturnsTrimmedComment()
    {
        var provider = Render<MudDialogProvider>();
        var dialogs = Services.GetRequiredService<IDialogService>();
        IDialogReference? reference = null;
        await provider.InvokeAsync(async () => reference = await dialogs.ShowAsync<DenyTransferDialog>("deny"));

        provider.WaitForAssertion(() =>
            Assert.True(provider.Find("[data-testid=deny-confirm]").HasAttribute("disabled")));

        provider.Find("textarea").Input("  Nicht zuständig  ");
        provider.WaitForAssertion(() =>
            Assert.False(provider.Find("[data-testid=deny-confirm]").HasAttribute("disabled")));

        provider.Find("[data-testid=deny-confirm]").Click();
        var result = await reference!.Result;

        Assert.False(result!.Canceled);
        Assert.Equal("Nicht zuständig", result.Data);
    }
}
