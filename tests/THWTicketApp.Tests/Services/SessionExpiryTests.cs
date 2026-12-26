using System.Net;
using Microsoft.JSInterop;
using NSubstitute;
using THWTicketApp.Shared.Services;
using THWTicketApp.Tests.Helpers;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Services;

/// <summary>
/// A revoked or expired session must sign the user out, but a 401 for missing
/// permissions, a server error or a lost connection must not.
/// </summary>
public class SessionExpiryTests
{
    private readonly CapturingHttpMessageHandler _handler = new();
    private readonly IIndexedDbService _db = Substitute.For<IIndexedDbService>();
    private readonly InMemoryLocalStorageService _storage = new();
    private int _expiredEvents;

    private async Task<TrueDeskApiService> BuildAsync(string token = "tok", string refreshToken = "")
    {
        await _storage.SetItemAsync("auth_token", token);
        await _storage.SetItemAsync("auth_refresh_token", refreshToken);
        await _storage.SetItemAsync("auth_username", "anna");
        await _storage.SetItemAsync("auth_userid", "userA");
        var settings = new AppSettings { ApiBaseUrl = "https://host.test/api/v2", ConnectionTimeoutSeconds = 30 };
        var sut = new TrueDeskApiService(new HttpClient(_handler), settings, _storage, Substitute.For<IJSRuntime>(), _db);
        await sut.TryRestoreSessionAsync();
        sut.SessionExpiredDetected += () => _expiredEvents++;
        Assert.True(sut.IsAuthenticated);
        return sut;
    }

    private static Task RequestAsync(TrueDeskApiService sut) => sut.GetTicketRawAsync("1001");

    [Fact]
    public async Task Rejected_token_ends_the_session_but_keeps_offline_data()
    {
        _handler.SetDefault(HttpStatusCode.Unauthorized);
        var sut = await BuildAsync();

        await RequestAsync(sut);

        Assert.False(sut.IsAuthenticated);
        Assert.True(sut.SessionExpired);
        Assert.Equal(1, _expiredEvents);
        Assert.Null(await _storage.GetItemAsync("auth_token"));
        // Kept so that a login as someone else purges the previous user's data.
        Assert.Equal("userA", await _storage.GetItemAsync("auth_userid"));
        await _db.DidNotReceive().ClearPendingActionsAsync();
        await _db.DidNotReceive().ClearTicketCacheAsync();
    }

    [Fact]
    public async Task Missing_permission_keeps_the_session()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v2/tickets/1001", HttpStatusCode.Unauthorized);
        _handler.RespondTo(HttpMethod.Get, "/api/v2/login", HttpStatusCode.OK);
        var sut = await BuildAsync();

        await RequestAsync(sut);

        Assert.True(sut.IsAuthenticated);
        Assert.Equal(0, _expiredEvents);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Server_error_during_the_check_keeps_the_session(HttpStatusCode status)
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v2/login", status);
        _handler.SetDefault(HttpStatusCode.Unauthorized);
        var sut = await BuildAsync();

        await RequestAsync(sut);

        Assert.True(sut.IsAuthenticated);
    }

    [Fact]
    public async Task Lost_connection_during_the_check_keeps_the_session()
    {
        _handler.RespondTo(r => r.RequestUri!.AbsolutePath.EndsWith("/login"), _ => throw new HttpRequestException("offline"));
        _handler.SetDefault(HttpStatusCode.Unauthorized);
        var sut = await BuildAsync();

        await RequestAsync(sut);

        Assert.True(sut.IsAuthenticated);
    }

    [Fact]
    public async Task Parallel_rejections_end_the_session_once()
    {
        _handler.SetDefault(HttpStatusCode.Unauthorized);
        var sut = await BuildAsync();

        await Task.WhenAll(RequestAsync(sut), RequestAsync(sut), RequestAsync(sut));

        Assert.Equal(1, _expiredEvents);
    }

    [Fact]
    public async Task Passkey_session_ends_when_the_refresh_token_is_rejected()
    {
        _handler.SetDefault(HttpStatusCode.Unauthorized);
        var sut = await BuildAsync("a.b.c", "refresh");

        await RequestAsync(sut);

        Assert.False(sut.IsAuthenticated);
    }

    [Fact]
    public async Task Passkey_session_survives_a_failing_refresh_endpoint()
    {
        _handler.RespondTo(HttpMethod.Post, "/api/v2/token", HttpStatusCode.InternalServerError);
        _handler.SetDefault(HttpStatusCode.Unauthorized);
        var sut = await BuildAsync("a.b.c", "refresh");

        await RequestAsync(sut);

        Assert.True(sut.IsAuthenticated);
    }

    [Fact]
    public async Task Next_login_clears_the_expired_state()
    {
        _handler.RespondTo(HttpMethod.Post, "/api/v1/login", HttpStatusCode.OK, "{\"accessToken\":\"new\",\"user\":{\"_id\":\"userA\"}}");
        _handler.SetDefault(HttpStatusCode.Unauthorized);
        var sut = await BuildAsync();
        await sut.CheckSessionAsync();
        Assert.True(sut.SessionExpired);

        Assert.True(await sut.AuthenticateAsync("anna", "pw"));

        Assert.False(sut.SessionExpired);
        await _db.DidNotReceive().ClearPendingActionsAsync();
    }

    [Fact]
    public async Task Sync_leaves_the_queue_untouched_when_the_session_ends()
    {
        var api = Substitute.For<ITrueDeskApiService>();
        var expired = false;
        api.SessionExpired.Returns(_ => expired);
        api.GetTicketRawAsync("1001").Returns(_ => { expired = true; return (401, ""); });
        _db.GetPendingActionsAsync().Returns(
            "[{\"id\":1,\"actionType\":\"UpdateStatus\",\"ticketId\":\"t1\",\"ticketUid\":1001,\"statusId\":\"s1\",\"ticketUpdatedAt\":\"2026-04-05T12:00:00.0000000Z\"}," +
            "{\"id\":2,\"actionType\":\"AddComment\",\"ticketId\":\"t2\",\"ticketUid\":1002,\"ownerId\":\"u\",\"content\":\"hi\"}]");
        var sync = new SyncService(_db, api, new AppStateService());

        Assert.False(await sync.SyncPendingActionsAsync());

        await api.Received(1).GetTicketRawAsync("1001");
        await api.DidNotReceive().AddCommentAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
        await _db.DidNotReceive().MarkActionConflictedAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<string>());
        await _db.DidNotReceive().RemovePendingActionAsync(Arg.Any<int>());
        await _db.DidNotReceiveWithAnyArgs().UpdateRetryStateAsync(default, default!, default, default!);
    }
}
