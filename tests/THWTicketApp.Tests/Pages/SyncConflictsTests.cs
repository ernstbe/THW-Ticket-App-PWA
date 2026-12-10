using Bunit;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using THWTicketApp.Shared.Data;
using THWTicketApp.Shared.Services;
using THWTicketApp.Web.Pages;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Pages;

public class SyncConflictsTests : BunitContext, IAsyncLifetime
{
    private readonly ISyncService _sync;

    public SyncConflictsTests()
    {
        _sync = Substitute.For<ISyncService>();
        _sync.GetConflictedActionsAsync().Returns(new List<PendingAction>());

        var jsRuntime = Substitute.For<IJSRuntime>();
        var localStorage = new LocalStorageService(jsRuntime);
        var localization = new LocalizationService(localStorage);

        Services.AddMudServices();
        Services.AddSingleton(_sync);
        Services.AddSingleton(localization);
        Services.AddAuthorizationCore();
        Services.AddSingleton<AuthenticationStateProvider>(new AlwaysAuthenticatedProvider());

        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // bunit 2.x registers async-only services (e.g. MudBlazor.KeyInterceptorService)
    // that throw when the container is disposed synchronously. Route xUnit's
    // cleanup through BunitContext.DisposeAsync so async disposal runs first.
    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    [Fact]
    public void Renders_successAlert_whenNoConflicts()
    {
        var cut = Render<SyncConflicts>();
        cut.WaitForAssertion(() =>
            Assert.Contains("Sync-Konflikte", cut.Markup));
    }

    [Fact]
    public void Renders_oneCardPerConflict_withDataAttribute()
    {
        _sync.GetConflictedActionsAsync().Returns(new List<PendingAction>
        {
            new() { Id = 1, ActionType = "AddComment", ConflictType = ConflictType.TicketUpdated, ConflictReason = "r1", CreatedAt = DateTime.UtcNow, IsConflicted = true },
            new() { Id = 2, ActionType = "UpdateStatus", ConflictType = ConflictType.StatusChanged, ConflictReason = "r2", CreatedAt = DateTime.UtcNow, IsConflicted = true },
            new() { Id = 3, ActionType = "AddNote", ConflictType = ConflictType.TicketDeleted, ConflictReason = "r3", CreatedAt = DateTime.UtcNow, IsConflicted = true }
        });

        var cut = Render<SyncConflicts>();

        cut.WaitForAssertion(() =>
        {
            var cards = cut.FindAll("[data-conflict-type]");
            Assert.Equal(3, cards.Count);
            Assert.Equal("TicketUpdated", cards[0].GetAttribute("data-conflict-type"));
            Assert.Equal("StatusChanged", cards[1].GetAttribute("data-conflict-type"));
            Assert.Equal("TicketDeleted", cards[2].GetAttribute("data-conflict-type"));
        });
    }

    [Fact]
    public void Renders_translatesNewR21ActionTypes()
    {
        _sync.GetConflictedActionsAsync().Returns(new List<PendingAction>
        {
            new() { Id = 1, ActionType = "UpdateTicketFields", ConflictType = ConflictType.TicketUpdated, ConflictReason = "r", CreatedAt = DateTime.UtcNow, IsConflicted = true },
            new() { Id = 2, ActionType = "DeleteTicket", ConflictType = ConflictType.TicketDeleted, ConflictReason = "r", CreatedAt = DateTime.UtcNow, IsConflicted = true },
            new() { Id = 3, ActionType = "UploadAttachment", ConflictType = ConflictType.TicketUpdated, ConflictReason = "r", CreatedAt = DateTime.UtcNow, IsConflicted = true }
        });

        var cut = Render<SyncConflicts>();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Ticket-Felder aktualisieren", cut.Markup);
            Assert.Contains("Ticket löschen", cut.Markup);
            Assert.Contains("Anhang hochladen", cut.Markup);
        });
    }

    // ---------------------------------------------------------------------
    // Branch-metadata unit tests — rendered component instance required
    // since GetConflictBranch/TranslateActionType now use L.T()
    // ---------------------------------------------------------------------

    [Fact]
    public void GetConflictBranch_TicketDeleted_disablesForceApply()
    {
        var cut = Render<SyncConflicts>();
        var branch = cut.Instance.GetConflictBranch(ConflictType.TicketDeleted);
        Assert.False(branch.AllowForceApply);
        Assert.Equal(Severity.Error, branch.AlertSeverity);
    }

    [Fact]
    public void GetConflictBranch_PermissionRevoked_disablesForceApply()
    {
        var cut = Render<SyncConflicts>();
        var branch = cut.Instance.GetConflictBranch(ConflictType.PermissionRevoked);
        Assert.False(branch.AllowForceApply);
        Assert.Equal(Severity.Error, branch.AlertSeverity);
    }

    [Fact]
    public void GetConflictBranch_StatusChanged_allowsForceApplyAsWarning()
    {
        var cut = Render<SyncConflicts>();
        var branch = cut.Instance.GetConflictBranch(ConflictType.StatusChanged);
        Assert.True(branch.AllowForceApply);
        Assert.Equal(Severity.Warning, branch.AlertSeverity);
    }

    [Fact]
    public void GetConflictBranch_TicketUpdated_allowsForceApplyAsWarning()
    {
        var cut = Render<SyncConflicts>();
        var branch = cut.Instance.GetConflictBranch(ConflictType.TicketUpdated);
        Assert.True(branch.AllowForceApply);
        Assert.Equal(Severity.Warning, branch.AlertSeverity);
    }

    [Fact]
    public void GetConflictBranch_TransferAlreadyPending_allowsRetry()
    {
        var cut = Render<SyncConflicts>();
        var branch = cut.Instance.GetConflictBranch(ConflictType.TransferAlreadyPending);
        Assert.True(branch.AllowForceApply);
    }

    [Theory]
    [InlineData("UpdateTicketFields", "Ticket-Felder aktualisieren")]
    [InlineData("DeleteTicket", "Ticket löschen")]
    [InlineData("UploadAttachment", "Anhang hochladen")]
    [InlineData("AddComment", "Kommentar hinzufügen")]
    [InlineData("RequestGroupTransfer", "Gruppenwechsel anfragen")]
    [InlineData("SomethingUnknown", "SomethingUnknown")]
    public void TranslateActionType_matchesExpectedGermanLabels(string actionType, string expected)
    {
        var cut = Render<SyncConflicts>();
        Assert.Equal(expected, cut.Instance.TranslateActionType(actionType));
    }

    private sealed class AlwaysAuthenticatedProvider : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            var identity = new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, "test")],
                "test");
            return Task.FromResult(new AuthenticationState(new System.Security.Claims.ClaimsPrincipal(identity)));
        }
    }
}
