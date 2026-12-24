using System.Net;
using System.Reflection;
using Microsoft.JSInterop;
using NSubstitute;
using THWTicketApp.Shared.Services;
using THWTicketApp.Tests.Helpers;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Services;

/// <summary>
/// Auth-state hardening on lock/logout/login (issues #208, #217).
/// </summary>
public class TrueDeskApiServiceAuthStateTests
{
    private readonly CapturingHttpMessageHandler _handler = new();
    private readonly IIndexedDbService _db = Substitute.For<IIndexedDbService>();
    private readonly InMemoryLocalStorageService _storage = new();

    private TrueDeskApiService Build()
    {
        var settings = new AppSettings { ApiBaseUrl = "https://host.test/api/v1", ConnectionTimeoutSeconds = 30 };
        return new TrueDeskApiService(new HttpClient(_handler), settings, _storage, Substitute.For<IJSRuntime>(), _db);
    }

    private static void SetPrivate(object target, string field, object? value) =>
        target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(target, value);

    private static object? GetPrivate(object target, string field) =>
        target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target);

    [Fact]
    public async Task Logout_purges_offline_cache()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var sut = Build();
        SetPrivate(sut, "_authToken", "tok"); // IsAuthenticated; no passkey stored -> full logout

        await sut.LogoutAsync();

        await _db.Received(1).ClearTicketCacheAsync();
        await _db.Received(1).ClearPendingActionsAsync();
        await _db.Received(1).ClearSyncLogAsync();
    }

    [Fact]
    public async Task Login_as_different_user_purges_previous_users_cache()
    {
        await _storage.SetItemAsync("auth_userid", "userA");
        _handler.RespondTo(HttpMethod.Post, "/api/v1/login", HttpStatusCode.OK,
            "{\"accessToken\":\"tok\",\"user\":{\"_id\":\"userB\"}}");
        var sut = Build();

        Assert.True(await sut.AuthenticateAsync("user", "pass"));
        await _db.Received(1).ClearTicketCacheAsync();
    }

    [Fact]
    public async Task Login_as_same_user_keeps_cache()
    {
        await _storage.SetItemAsync("auth_userid", "userA");
        _handler.RespondTo(HttpMethod.Post, "/api/v1/login", HttpStatusCode.OK,
            "{\"accessToken\":\"tok\",\"user\":{\"_id\":\"userA\"}}");
        var sut = Build();

        Assert.True(await sut.AuthenticateAsync("user", "pass"));
        await _db.DidNotReceive().ClearTicketCacheAsync();
    }

    // Login keeps issuing the per-device token via v1; the data calls go to v2.
    [Fact]
    public async Task Authenticate_withV2BaseUrl_getsDeviceTokenFromV1Login_andSendsItToV2()
    {
        var sut = BuildV2();
        _handler.RespondTo(HttpMethod.Post, "/api/v1/login", HttpStatusCode.OK,
            "{\"accessToken\":\"device-token\",\"user\":{\"_id\":\"u1\"}}");

        Assert.True(await sut.AuthenticateAsync("u", "p"));
        await sut.GetGroupsAsync();

        var request = _handler.Requests[^1];
        Assert.Equal("u1", sut.CurrentUserId);
        Assert.Equal("/api/v2/groups", request.RequestUri!.AbsolutePath);
        Assert.Equal("device-token", request.Headers.GetValues("accesstoken").Single());
        Assert.Null(request.Headers.Authorization);
    }

    [Fact]
    public async Task Passkey_login_sendsJwtAsBearer_andReadsUserIdFromBase64UrlPayload()
    {
        // Payload is base64URL of {"user":{"_id":"abc??>","fullname":"Max"}}; it
        // contains an underscore, so it only decodes with base64URL translation (#203).
        const string jwt =
            "eyJhbGciOiJIUzI1NiJ9." +
            "eyJ1c2VyIjp7Il9pZCI6ImFiYz8_PiIsImZ1bGxuYW1lIjoiTWF4In19.x";
        var sut = BuildV2();
        _handler.RespondTo(HttpMethod.Post, "/api/v2/webauthn/auth/verify", HttpStatusCode.OK,
            $"{{\"token\":\"{jwt}\",\"refreshToken\":\"r\"}}");

        Assert.True(await sut.VerifyWebauthnAuthenticationAsync("u", "{}"));
        await sut.GetGroupsAsync();

        var request = _handler.Requests[^1];
        Assert.Equal("abc??>", sut.CurrentUserId);
        Assert.Equal($"Bearer {jwt}", request.Headers.Authorization!.ToString());
        Assert.False(request.Headers.Contains("accesstoken"));
    }

    private TrueDeskApiService BuildV2() => new(
        new HttpClient(_handler),
        new AppSettings { ApiBaseUrl = "https://host.test/api/v2", ConnectionTimeoutSeconds = 30 },
        _storage,
        Substitute.For<IJSRuntime>());

    [Fact]
    public async Task Passkey_lock_clears_cached_admin_flag()
    {
        await _storage.SetItemAsync("passkey_credential_id", "cred-1"); // -> lock branch
        var sut = Build();
        SetPrivate(sut, "_authToken", "tok");
        SetPrivate(sut, "_isAdminCached", true);

        await sut.LogoutAsync();

        Assert.Null(GetPrivate(sut, "_isAdminCached"));
    }
}
