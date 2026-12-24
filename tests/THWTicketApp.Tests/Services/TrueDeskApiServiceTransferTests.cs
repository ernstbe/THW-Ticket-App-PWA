using System.Net;
using System.Text.Json;
using Microsoft.JSInterop;
using NSubstitute;
using THWTicketApp.Shared.Models;
using THWTicketApp.Shared.Services;
using THWTicketApp.Tests.Helpers;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Services;

// Group transfer approval (trudesk-thw #group-transfer-approval): v2-only
// endpoints, status-code mapping of the 202 transfer-request flow.
public class TrueDeskApiServiceTransferTests
{
    private readonly CapturingHttpMessageHandler _handler = new();

    private TrueDeskApiService MakeSut(string baseUrl = "https://host.test/api/v2")
    {
        var settings = new AppSettings { ApiBaseUrl = baseUrl, ConnectionTimeoutSeconds = 30 };
        var localStorage = new LocalStorageService(Substitute.For<IJSRuntime>());
        var sut = new TrueDeskApiService(new HttpClient(_handler), settings, localStorage, Substitute.For<IJSRuntime>());
        typeof(TrueDeskApiService)
            .GetField("_authToken", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(sut, "jwt");
        return sut;
    }

    private HttpRequestMessage LastRequest => _handler.Requests[^1];
    private string LastBody => _handler.RequestBodies[^1];

    private const string TransferJson = """
        {"_id":"tr1","status":"pending","reason":"Zuständig","ticket":{"_id":"t1","uid":1001,"subject":"Pumpe"},
         "fromGroup":{"_id":"g1","name":"B-Zug"},"toGroup":{"_id":"g2","name":"Stab"},
         "requestedBy":{"_id":"u1","username":"anna","fullname":"Anna A."},
         "createdAt":"2026-12-01T10:00:00Z","canDecide":true,"canWithdraw":false,
         "previousDenials":[{"_id":"tr0","decisionComment":"Nicht zuständig","decidedBy":{"_id":"u9","username":"bob"}}]}
        """;

    [Fact]
    public void SupportsGroupTransfers_onlyInV2()
    {
        Assert.True(MakeSut().SupportsGroupTransfers);
        Assert.False(MakeSut("https://host.test/api/v1").SupportsGroupTransfers);
    }

    [Fact]
    public async Task GetTransferTargetGroupsAsync_asksForForeignGroupsToo()
    {
        await MakeSut().GetTransferTargetGroupsAsync();
        Assert.Equal("/api/v2/groups?scope=transfer", LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetOwnGroupIdsAsync_callsMemberFilter()
    {
        _handler.RespondTo(HttpMethod.Get, u => u.AbsolutePath == "/api/v2/groups", HttpStatusCode.OK,
            """{"success":true,"groups":[{"_id":"g1","name":"A"},{"_id":"g2","name":"B"}]}""");

        var ids = await MakeSut().GetOwnGroupIdsAsync();

        Assert.Equal(["g1", "g2"], ids);
        Assert.Contains("member=true", LastRequest.RequestUri!.Query);
    }

    [Fact]
    public async Task RequestGroupTransferAsync_202_returnsRequestedWithParsedRequest()
    {
        _handler.RespondTo(HttpMethod.Put, "/api/v2/tickets/1001", HttpStatusCode.Accepted,
            "{\"success\":true,\"transferRequest\":" + TransferJson + "}");

        var result = await MakeSut().RequestGroupTransferAsync("t1", 1001, "g2", "Zuständig");

        Assert.Equal(GroupChangeOutcome.Requested, result.Outcome);
        Assert.Equal("tr1", result.TransferRequest?.Id);
        Assert.Equal("Stab", result.TransferRequest?.ToGroup?.Name);
        using var body = JsonDocument.Parse(LastBody);
        var ticket = body.RootElement.GetProperty("ticket");
        Assert.Equal("g2", ticket.GetProperty("group").GetString());
        Assert.Equal("Zuständig", ticket.GetProperty("groupTransferReason").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, GroupChangeOutcome.Moved)]
    [InlineData(HttpStatusCode.BadRequest, GroupChangeOutcome.ReasonMissing)]
    [InlineData(HttpStatusCode.Forbidden, GroupChangeOutcome.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, GroupChangeOutcome.NotFound)]
    [InlineData(HttpStatusCode.Conflict, GroupChangeOutcome.AlreadyPending)]
    [InlineData(HttpStatusCode.InternalServerError, GroupChangeOutcome.Failed)]
    public async Task RequestGroupTransferAsync_mapsStatusCodes(HttpStatusCode status, GroupChangeOutcome expected)
    {
        _handler.RespondTo(HttpMethod.Put, "/api/v2/tickets/1001", status, "{\"success\":false,\"error\":\"nope\"}");

        var result = await MakeSut().RequestGroupTransferAsync("t1", 1001, "g2", "x");

        Assert.Equal(expected, result.Outcome);
        if (expected != GroupChangeOutcome.Moved) Assert.Equal("nope", result.Error);
    }

    [Fact]
    public async Task GetTransferRequestsAsync_passesBoxAndStatus_andParsesItems()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v2/transfer-requests", HttpStatusCode.OK,
            "{\"success\":true,\"count\":1,\"transferRequests\":[" + TransferJson + "]}");

        var resp = await MakeSut().GetTransferRequestsAsync("incoming", GroupTransferStatus.Pending);

        Assert.Contains("box=incoming", LastRequest.RequestUri!.Query);
        Assert.Contains("status=pending", LastRequest.RequestUri!.Query);
        var item = Assert.Single(resp!.TransferRequests);
        Assert.True(item.IsPending);
        Assert.True(item.CanDecide);
        Assert.Equal("Anna A.", item.RequestedBy?.DisplayName);
        Assert.Equal("Nicht zuständig", Assert.Single(item.PreviousDenials).DecisionComment);
    }

    [Fact]
    public async Task GetPendingTransferCountAsync_readsCount_andIsZeroInV1()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v2/transfer-requests/count", HttpStatusCode.OK, "{\"success\":true,\"count\":3}");

        Assert.Equal(3, await MakeSut().GetPendingTransferCountAsync());
        var before = _handler.Requests.Count;
        Assert.Equal(0, await MakeSut("https://host.test/api/v1").GetPendingTransferCountAsync());
        Assert.Equal(before, _handler.Requests.Count);
    }

    [Fact]
    public async Task GetTicketTransferRequestAsync_404_returnsNull()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v2/tickets/1001/transfer-request", HttpStatusCode.NotFound, "{\"success\":false}");

        Assert.Null(await MakeSut().GetTicketTransferRequestAsync(1001));
    }

    [Fact]
    public async Task ApproveTransferAsync_sendsAssignee_andParsesResult()
    {
        _handler.RespondTo(HttpMethod.Post, "/api/v2/transfer-requests/tr1/approve", HttpStatusCode.OK,
            "{\"success\":true,\"transferRequest\":" + TransferJson.Replace("\"pending\"", "\"approved\"") + "}");

        var result = await MakeSut().ApproveTransferAsync("tr1", "u5");

        Assert.True(result.Success);
        Assert.Equal(GroupTransferStatus.Approved, result.TransferRequest?.Status);
        Assert.Contains("\"assigneeId\":\"u5\"", LastBody);
    }

    [Fact]
    public async Task ApproveTransferAsync_withoutAssignee_sendsEmptyBody()
    {
        _handler.RespondTo(HttpMethod.Post, "/api/v2/transfer-requests/tr1/approve", HttpStatusCode.OK, "{\"success\":true}");

        await MakeSut().ApproveTransferAsync("tr1", null);

        Assert.Equal("{}", LastBody);
    }

    [Fact]
    public async Task DenyTransferAsync_409_reportsAlreadyDecided()
    {
        _handler.RespondTo(HttpMethod.Post, "/api/v2/transfer-requests/tr1/deny", HttpStatusCode.Conflict,
            "{\"success\":false,\"error\":\"Anfrage ist bereits entschieden\"}");

        var result = await MakeSut().DenyTransferAsync("tr1", "Nein");

        Assert.False(result.Success);
        Assert.Equal(409, result.StatusCode);
        Assert.Equal("Anfrage ist bereits entschieden", result.Error);
        Assert.Contains("\"comment\":\"Nein\"", LastBody);
    }

    [Fact]
    public async Task WithdrawTransferAsync_postsToWithdraw()
    {
        _handler.RespondTo(HttpMethod.Post, "/api/v2/transfer-requests/tr1/withdraw", HttpStatusCode.OK, "{\"success\":true}");

        var result = await MakeSut().WithdrawTransferAsync("tr1");

        Assert.True(result.Success);
        Assert.EndsWith("/api/v2/transfer-requests/tr1/withdraw", LastRequest.RequestUri!.AbsolutePath);
    }
}
