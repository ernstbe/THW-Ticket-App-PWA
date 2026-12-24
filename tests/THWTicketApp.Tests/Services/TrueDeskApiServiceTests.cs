using System.Net;
using System.Text.Json;
using System.Linq;
using Microsoft.JSInterop;
using NSubstitute;
using THWTicketApp.Shared.Services;
using THWTicketApp.Tests.Helpers;
using THWTicketApp.Web.Services;

namespace THWTicketApp.Tests.Services;

public class TrueDeskApiServiceTests
{
    private readonly CapturingHttpMessageHandler _handler = new();
    private readonly TrueDeskApiService _sut;

    public TrueDeskApiServiceTests()
    {
        var httpClient = new HttpClient(_handler);
        var settings = new AppSettings { ApiBaseUrl = "https://host.test/api/v1", ConnectionTimeoutSeconds = 30 };
        var jsRuntime = Substitute.For<IJSRuntime>();
        var localStorage = new LocalStorageService(jsRuntime);
        _sut = new TrueDeskApiService(httpClient, settings, localStorage, Substitute.For<Microsoft.JSInterop.IJSRuntime>());
    }

    private HttpRequestMessage LastRequest => _handler.Requests[^1];
    private string LastBody => _handler.RequestBodies[^1];

    // Builds a second SUT pointed at an /api/v2 base URL, sharing the same
    // capturing handler, so v2-path assertions can run alongside the v1 ones.
    private TrueDeskApiService MakeV2Sut()
    {
        var httpClient = new HttpClient(_handler);
        var settings = new AppSettings { ApiBaseUrl = "https://host.test/api/v2", ConnectionTimeoutSeconds = 30 };
        var jsRuntime = Substitute.For<IJSRuntime>();
        var localStorage = new LocalStorageService(jsRuntime);
        return new TrueDeskApiService(httpClient, settings, localStorage, Substitute.For<IJSRuntime>());
    }

    // -----------------------------------------------------------------
    // v2 switch: nothing but login/logout may still use /api/v1
    // -----------------------------------------------------------------

    [Fact]
    public async Task V2Mode_sendsNoRequestToV1()
    {
        var sut = MakeV2Sut();
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true}");

        await sut.GetTicketsAsync();
        await sut.GetTicketsPagedAsync();
        await sut.SearchTicketsAsync("funk");
        await sut.GetTicketRawAsync("1");
        await sut.GetUsersAsync();
        await sut.GetAssigneesAsync();
        await sut.GetTicketTypesAsync();
        await sut.GetStatusesAsync();
        await sut.GetTagsAsync();
        await sut.GetGroupsAsync();
        await sut.GetTicketsByGroupAsync("g1");
        await sut.CreateTicketAsync("s", "i", null, null, "g1", null);
        await sut.DeleteTicketAsync("t1", 1);
        await sut.UploadAttachmentAsync("t1", new MemoryStream([1]), "a.png");
        await sut.DeleteAttachmentAsync("t1", "a1");
        await sut.MarkNotificationReadAsync("n1");
        await sut.MarkAllNotificationsReadAsync();
        await sut.GetSessionsAsync();
        await sut.RevokeSessionAsync("d1");
        await sut.RevokeAllOtherSessionsAsync();
        await sut.GetWebPushVapidPublicKeyAsync();
        await sut.SubscribeWebPushAsync("e", "p", "a", null, null);
        await sut.UnsubscribeWebPushAsync("e");
        await sut.SubmitBugReportAsync("t", null, null);
        await sut.ListBugReportsAsync();
        await sut.SetBugReportResolvedAsync("b1", true);
        await sut.DeleteBugReportAsync("b1");
        await sut.CheckEmailAsync("a@host.test", "c");
        await sut.RegisterAsync("u", "f", "a@host.test", "p", "c");

        Assert.Equal(29, _handler.Requests.Count);
        Assert.All(_handler.Requests, r => Assert.StartsWith("/api/v2/", r.RequestUri!.AbsolutePath));
    }

    [Fact]
    public async Task GetTicketsAsync_v2_asksForAllTicketsInTheUsersGroups()
    {
        await MakeV2Sut().GetTicketsAsync();
        Assert.Contains("scope=groups", LastRequest.RequestUri!.Query);
    }

    [Fact]
    public async Task SearchTicketsAsync_v2_usesTicketSearchNotElasticsearch()
    {
        await MakeV2Sut().SearchTicketsAsync("funk gerät");
        Assert.Equal("/api/v2/tickets/search", LastRequest.RequestUri!.AbsolutePath);
        Assert.Equal("?search=funk%20ger%C3%A4t", LastRequest.RequestUri.Query);
    }

    [Fact]
    public async Task GetUsersAsync_v2_asksForAllAccounts()
    {
        await MakeV2Sut().GetUsersAsync();
        Assert.Equal("?type=all&limit=-1", LastRequest.RequestUri!.Query);
    }

    // -----------------------------------------------------------------
    // Assignees
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetAssigneesAsync_v2_withGroup_sendsGroupFilterAndNoPageLimit()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"accounts\":[]}");
        await MakeV2Sut().GetAssigneesAsync("grp1");

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/accounts", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("type=agents", LastRequest.RequestUri.Query);
        Assert.Contains("limit=-1", LastRequest.RequestUri.Query);
        Assert.Contains("group=grp1", LastRequest.RequestUri.Query);
    }

    [Fact]
    public async Task GetAssigneesAsync_v2_withoutGroup_omitsGroupFilter()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"accounts\":[]}");
        await MakeV2Sut().GetAssigneesAsync();

        Assert.DoesNotContain("group=", LastRequest.RequestUri!.Query);
    }

    [Fact]
    public async Task GetAssigneesAsync_v1_usesGetAssigneesEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"users\":[]}");
        await _sut.GetAssigneesAsync("grp1");

        Assert.Equal("/api/v1/users/getassignees", LastRequest.RequestUri!.AbsolutePath);
    }

    // -----------------------------------------------------------------
    // Teams
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetTeamsAsync_callsV2TeamsEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, "[{\"_id\":\"team1\"}]");
        var body = await _sut.GetTeamsAsync();

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/teams", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("team1", body);
    }

    // #270: both report endpoints require a query param the client used to omit.
    [Fact]
    public async Task GetHandoverReportAsync_sendsGroupIdAndFormat()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"markdown\":\"# x\"}");
        await _sut.GetHandoverReportAsync("grp1", "markdown");

        Assert.Equal("/api/v2/reports/handover", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("groupId=grp1", LastRequest.RequestUri!.Query);
        Assert.Contains("format=markdown", LastRequest.RequestUri!.Query);
    }

    [Fact]
    public async Task GetSitzungReportAsync_sendsSinceAndFormat()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"markdown\":\"# x\"}");
        await _sut.GetSitzungReportAsync("2026-06-01", "markdown");

        Assert.Equal("/api/v2/reports/sitzung", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("since=2026-06-01", LastRequest.RequestUri!.Query);
        Assert.Contains("format=markdown", LastRequest.RequestUri!.Query);
    }

    [Fact]
    public async Task GetTeamAsync_usesTeamIdInPath()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{}");
        await _sut.GetTeamAsync("abc123");

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/teams/abc123", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task CreateTeamAsync_postsJsonPayload()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{}");
        var ok = await _sut.CreateTeamAsync(new() { ["name"] = "Alpha", ["members"] = new[] { "u1", "u2" } });

        Assert.True(ok);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/teams", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"name\":\"Alpha\"", LastBody);
        Assert.Contains("\"members\"", LastBody);
    }

    [Fact]
    public async Task UpdateTeamAsync_putsToTeamId()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.UpdateTeamAsync("abc123", new() { ["name"] = "Renamed" });

        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/teams/abc123", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("Renamed", LastBody);
    }

    [Fact]
    public async Task DeleteTeamAsync_deletesTeamId()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.DeleteTeamAsync("abc123");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v2/teams/abc123", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task DeleteTeamAsync_returnsFalseOnError()
    {
        _handler.SetDefault(HttpStatusCode.InternalServerError);
        var ok = await _sut.DeleteTeamAsync("abc123");
        Assert.False(ok);
    }

    // -----------------------------------------------------------------
    // Departments
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetDepartmentsAsync_callsV2DepartmentsEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, "[]");
        await _sut.GetDepartmentsAsync();
        Assert.Equal("/api/v2/departments", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task UpdateDepartmentAsync_putsToDepartmentId()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.UpdateDepartmentAsync("d1", new() { ["name"] = "New" });
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/departments/d1", LastRequest.RequestUri!.AbsolutePath);
    }

    // -----------------------------------------------------------------
    // Ticket Templates
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetTicketTemplatesAsync_callsV2TicketTemplatesEndpoint()
    {
        // Authenticate so CanCallV2 (= IsAuthenticated) passes. The base URL
        // can stay v1 — trudesk's apiv2 middleware accepts the v1 accesstoken.
        typeof(TrueDeskApiService)
            .GetField("_authToken", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(_sut, "fake-token");
        _handler.SetDefault(HttpStatusCode.OK, "[]");
        await _sut.GetTicketTemplatesAsync();
        Assert.Equal("/api/v2/ticket-templates", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task CreateTicketTemplateAsync_postsJsonPayload()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.CreateTicketTemplateAsync(new()
        {
            ["name"] = "Einsatz-Nachbereitung",
            ["subject"] = "Einsatz vom {date}"
        });
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/ticket-templates", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("Einsatz-Nachbereitung", LastBody);
    }

    [Fact]
    public async Task CreateTicketTemplateAsync_serializesChecklistTitleObjects()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.CreateTicketTemplateAsync(new()
        {
            ["name"] = "Mit Checkliste",
            ["subject"] = "S",
            ["checklist"] = new List<Dictionary<string, object?>>
            {
                new() { ["title"] = "Fahrzeug prüfen" },
                new() { ["title"] = "Material zählen" }
            }
        });
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/ticket-templates", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"checklist\":[{\"title\":\"Fahrzeug pr", LastBody);
        Assert.Contains("Material z", LastBody);
    }

    [Fact]
    public async Task UpdateTicketTemplateAsync_putsChecklistReplacementArray()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.UpdateTicketTemplateAsync("tpl1", new()
        {
            ["name"] = "N",
            ["subject"] = "S",
            // Empty array must go out as-is: the server replaces the whole
            // checklist on update, so this is how "delete all items" works.
            ["checklist"] = new List<Dictionary<string, object?>>()
        });
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/ticket-templates/tpl1", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"checklist\":[]", LastBody);
    }

    [Fact]
    public async Task DeleteTicketTemplateAsync_callsV2Delete()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.DeleteTicketTemplateAsync("tpl1");
        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v2/ticket-templates/tpl1", LastRequest.RequestUri!.AbsolutePath);
    }

    // -----------------------------------------------------------------
    // Calendar
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetCalendarEventsAsync_forwardsStartAndEndAsQueryParams()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"events\":[]}");
        var start = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 5, 31, 23, 59, 59, DateTimeKind.Utc);

        await _sut.GetCalendarEventsAsync(start, end);

        Assert.Equal("/api/v2/calendar/events", LastRequest.RequestUri!.AbsolutePath);
        var query = LastRequest.RequestUri!.Query;
        // Backend reads req.query.start and req.query.end — exact names matter.
        Assert.Contains("start=", query);
        Assert.Contains("end=", query);
        Assert.DoesNotContain("from=", query);
        Assert.DoesNotContain("to=", query);
        Assert.Contains("2026-05-01", query);
        Assert.Contains("2026-05-31", query);
    }

    // -----------------------------------------------------------------
    // Ticket tags (read-modify-write)
    // -----------------------------------------------------------------

    [Fact]
    public async Task UpdateTicketTagsAsync_putsTagsArrayToTicket()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.UpdateTicketTagsAsync("t1", 1001, new[] { "tag-a", "tag-b" });

        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        // v1 keys ticket mutations off the Mongo _id, not the uid.
        Assert.Equal("/api/v1/tickets/t1", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("tag-a", LastBody);
        Assert.Contains("tag-b", LastBody);
    }

    // -----------------------------------------------------------------
    // Additional assignees
    // -----------------------------------------------------------------

    [Fact]
    public async Task SetAdditionalAssigneesAsync_v1_putsArrayToIdAdditionalAssigneesEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true}");
        var ok = await _sut.SetAdditionalAssigneesAsync("t1", 1001, new[] { "u1", "u2" });

        Assert.True(ok);
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v1/tickets/t1/additional-assignees", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"additionalAssignees\":[\"u1\",\"u2\"]", LastBody);
    }

    [Fact]
    public async Task SetAdditionalAssigneesAsync_v2_putsArrayToUidAdditionalAssigneesEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true}");
        var ok = await MakeV2Sut().SetAdditionalAssigneesAsync("t1", 1001, new[] { "u1", "u2" });

        Assert.True(ok);
        Assert.Equal("/api/v2/tickets/1001/additional-assignees", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"additionalAssignees\":[\"u1\",\"u2\"]", LastBody);
    }

    [Fact]
    public async Task SetAdditionalAssigneesAsync_emptyListSendsEmptyArrayToClear()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true}");
        var ok = await _sut.SetAdditionalAssigneesAsync("t1", 1001, []);

        Assert.True(ok);
        Assert.Contains("\"additionalAssignees\":[]", LastBody);
    }

    [Fact]
    public async Task SetAdditionalAssigneesAsync_returnsFalseOnError()
    {
        _handler.SetDefault(HttpStatusCode.InternalServerError);
        var ok = await _sut.SetAdditionalAssigneesAsync("t1", 1001, new[] { "u1" });
        Assert.False(ok);
    }

    [Fact]
    public async Task SetAdditionalAssigneesAsync_returnsFalseForEmptyTicketIdWithoutHttpCall()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.SetAdditionalAssigneesAsync("", 1001, new[] { "u1" });
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task AddTagToTicketAsync_appendsToExistingTags()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v1/tickets/t1", HttpStatusCode.OK,
            "{\"_id\":\"t1\",\"tags\":[{\"_id\":\"tag-a\"}]}");
        _handler.RespondTo(HttpMethod.Put, "/api/v1/tickets/t1", HttpStatusCode.OK);

        var ok = await _sut.AddTagToTicketAsync("t1", 1001, "tag-b");

        Assert.True(ok);
        Assert.Equal(2, _handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, _handler.Requests[0].Method);
        Assert.Equal(HttpMethod.Put, _handler.Requests[1].Method);
        var putBody = _handler.RequestBodies[1];
        Assert.Contains("tag-a", putBody);
        Assert.Contains("tag-b", putBody);
    }

    [Fact]
    public async Task AddTagToTicketAsync_isIdempotentWhenTagAlreadyPresent()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v1/tickets/t1", HttpStatusCode.OK,
            "{\"_id\":\"t1\",\"tags\":[\"tag-a\"]}");

        var ok = await _sut.AddTagToTicketAsync("t1", 1001, "tag-a");

        Assert.True(ok);
        // Only the GET should have been made — no PUT follow-up
        Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Get, _handler.Requests[0].Method);
    }

    [Fact]
    public async Task RemoveTagFromTicketAsync_removesMatchingId()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v1/tickets/t1", HttpStatusCode.OK,
            "{\"_id\":\"t1\",\"tags\":[\"tag-a\",\"tag-b\",\"tag-c\"]}");
        _handler.RespondTo(HttpMethod.Put, "/api/v1/tickets/t1", HttpStatusCode.OK);

        var ok = await _sut.RemoveTagFromTicketAsync("t1", 1001, "tag-b");

        Assert.True(ok);
        var putBody = _handler.RequestBodies[1];
        Assert.Contains("tag-a", putBody);
        Assert.Contains("tag-c", putBody);
        Assert.DoesNotContain("tag-b", putBody);
    }

    [Fact]
    public async Task RemoveTagFromTicketAsync_isNoOpWhenTagAbsent()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v1/tickets/t1", HttpStatusCode.OK,
            "{\"_id\":\"t1\",\"tags\":[\"tag-a\"]}");

        var ok = await _sut.RemoveTagFromTicketAsync("t1", 1001, "tag-zzz");

        Assert.True(ok);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task AddTagToTicketAsync_returnsFalseWhenGetFails()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v1/tickets/t1", HttpStatusCode.NotFound);

        var ok = await _sut.AddTagToTicketAsync("t1", 1001, "tag-a");

        Assert.False(ok);
    }

    // -----------------------------------------------------------------
    // Ticket mutations: v1 keys off _id, v2 keys off uid (Fix A)
    // -----------------------------------------------------------------

    [Fact]
    public async Task DeleteTicketAsync_v1_usesId()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.DeleteTicketAsync("t1", 1001);

        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v1/tickets/t1", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task DeleteTicketAsync_v2_usesUid()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await MakeV2Sut().DeleteTicketAsync("t1", 1001);

        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/1001", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task UpdateTicketStatusAsync_v1_usesIdFlatPayload()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.UpdateTicketStatusAsync("t1", 1001, "s-open");

        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v1/tickets/t1", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"status\":\"s-open\"", LastBody);
        Assert.DoesNotContain("\"ticket\"", LastBody);
    }

    [Fact]
    public async Task UpdateTicketStatusAsync_v2_usesUidWrappedPayload()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await MakeV2Sut().UpdateTicketStatusAsync("t1", 1001, "s-open");

        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/1001", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"ticket\"", LastBody);
        Assert.Contains("\"status\":\"s-open\"", LastBody);
    }

    [Fact]
    public async Task AssignTicketAsync_v1_usesId()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.AssignTicketAsync("t1", 1001, "u9");

        Assert.Equal("/api/v1/tickets/t1", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"assignee\":\"u9\"", LastBody);
    }

    [Fact]
    public async Task AssignTicketAsync_v2_usesUid()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await MakeV2Sut().AssignTicketAsync("t1", 1001, "u9");

        Assert.Equal("/api/v2/tickets/1001", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"ticket\"", LastBody);
        Assert.Contains("\"assignee\":\"u9\"", LastBody);
    }

    [Fact]
    public async Task ClearTicketAssigneeAsync_v1_usesId()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.ClearTicketAssigneeAsync("t1", 1001);

        Assert.Equal("/api/v1/tickets/t1", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"assignee\":null", LastBody);
    }

    [Fact]
    public async Task ClearTicketAssigneeAsync_v2_usesUid()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await MakeV2Sut().ClearTicketAssigneeAsync("t1", 1001);

        Assert.Equal("/api/v2/tickets/1001", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"assignee\":null", LastBody);
    }

    [Fact]
    public async Task UpdateTicketTagsAsync_v2_usesUidWrappedPayload()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await MakeV2Sut().UpdateTicketTagsAsync("t1", 1001, new[] { "tag-a" });

        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/1001", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"ticket\"", LastBody);
        Assert.Contains("tag-a", LastBody);
    }

    [Fact]
    public async Task AddTagToTicketAsync_v2_getsAndPutsByUid()
    {
        _handler.RespondTo(HttpMethod.Get, "/api/v2/tickets/1001", HttpStatusCode.OK,
            "{\"_id\":\"t1\",\"uid\":1001,\"tags\":[{\"_id\":\"tag-a\"}]}");
        _handler.RespondTo(HttpMethod.Put, "/api/v2/tickets/1001", HttpStatusCode.OK);

        var ok = await MakeV2Sut().AddTagToTicketAsync("t1", 1001, "tag-b");

        Assert.True(ok);
        Assert.Equal(2, _handler.Requests.Count);
        Assert.Equal("/api/v2/tickets/1001", _handler.Requests[0].RequestUri!.AbsolutePath);
        Assert.Equal("/api/v2/tickets/1001", _handler.Requests[1].RequestUri!.AbsolutePath);
        Assert.Contains("tag-a", _handler.RequestBodies[1]);
        Assert.Contains("tag-b", _handler.RequestBodies[1]);
    }

    // -----------------------------------------------------------------
    // Comments (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task AddCommentAsync_postsToV2TicketUidComments()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.AddCommentAsync("42", "owner1", "Hello world");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/42/comments", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"comment\":\"Hello world\"", LastBody);
        Assert.DoesNotContain("ownerId", LastBody);
    }

    [Fact]
    public async Task AddCommentAsync_returnsFalseOnEmptyComment()
    {
        var ok = await _sut.AddCommentAsync("42", "owner1", "  ");
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task AddCommentAsync_returnsFalseOnServerError()
    {
        _handler.SetDefault(HttpStatusCode.InternalServerError);
        var ok = await _sut.AddCommentAsync("42", "owner1", "test");
        Assert.False(ok);
    }

    // -----------------------------------------------------------------
    // Notes (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task AddNoteAsync_postsToV2TicketUidNotes()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.AddNoteAsync("42", "owner1", "Internal note");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/42/notes", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"note\":\"Internal note\"", LastBody);
        Assert.DoesNotContain("owner", LastBody);
        Assert.DoesNotContain("ticketid", LastBody);
    }

    [Fact]
    public async Task AddNoteAsync_returnsFalseOnEmptyNote()
    {
        var ok = await _sut.AddNoteAsync("42", "owner1", "");
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    // -----------------------------------------------------------------
    // Subscribe (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task SubscribeToTicketAsync_putsToV2TicketUidSubscribe()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.SubscribeToTicketAsync("42", true);

        Assert.True(ok);
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/42/subscribe", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"subscribe\":true", LastBody);
        Assert.DoesNotContain("user", LastBody);
    }

    [Fact]
    public async Task SubscribeToTicketAsync_returnsFalseOnEmptyUid()
    {
        var ok = await _sut.SubscribeToTicketAsync("", true);
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    // -----------------------------------------------------------------
    // EditTicketAsync dueDate handling
    // -----------------------------------------------------------------

    [Fact]
    public async Task EditTicketAsync_sendsDueDateWhenSet()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var due = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Utc);
        var ok = await _sut.EditTicketAsync(new Shared.Models.Ticket { Id = "t1", Subject = "S", DueDate = due });

        Assert.True(ok);
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v1/tickets/t1", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"dueDate\":\"2030-01-15T00:00:00.0000000Z\"", LastBody);
    }

    [Fact]
    public async Task EditTicketAsync_sendsNullDueDateWhenCleared()
    {
        // A missing key means "leave unchanged" on the server, so clearing
        // a due date must serialize as an explicit null.
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.EditTicketAsync(new Shared.Models.Ticket { Id = "t1", Subject = "S" });

        Assert.True(ok);
        Assert.Contains("\"dueDate\":null", LastBody);
    }

    [Fact]
    public async Task EditTicketAsync_omitsDueDateWhenExcluded()
    {
        // Partial updates from the offline sync queue must not touch the
        // server-side due date — the key has to be absent entirely.
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.EditTicketAsync(new Shared.Models.Ticket { Id = "t1", Subject = "S" }, includeDueDate: false);

        Assert.True(ok);
        Assert.DoesNotContain("dueDate", LastBody);
    }

    // -----------------------------------------------------------------
    // Overdue (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetOverdueTicketsAsync_callsV2Endpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"tickets\":[]}");
        await _sut.GetOverdueTicketsAsync();

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/overdue", LastRequest.RequestUri!.AbsolutePath);
    }

    // -----------------------------------------------------------------
    // Notifications (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetNotificationsAsync_callsV2Endpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"notifications\":[]}");
        await _sut.GetNotificationsAsync();

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/users/notifications", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetNotificationCountAsync_callsV2CountEndpoint()
    {
        // Switch to v2 base URL so CanCallV2 guard passes
        var settings = (AppSettings)typeof(TrueDeskApiService)
            .GetField("_settings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(_sut)!;
        settings.ApiBaseUrl = "https://host.test/api/v2";
        // Set _authToken via reflection so the IsAuthenticated guard passes
        typeof(TrueDeskApiService)
            .GetField("_authToken", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(_sut, "fake-token");
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"count\":5}");

        var count = await _sut.GetNotificationCountAsync();

        Assert.Equal(5, count);
        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/users/notifications/count", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetNotificationCountAsync_returnsZeroWhenNotAuthenticated()
    {
        var count = await _sut.GetNotificationCountAsync();
        Assert.Equal(0, count);
        Assert.Empty(_handler.Requests);
    }

    // -----------------------------------------------------------------
    // Stats (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetTicketStatsAsync_callsV2StatsWithTimespan()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"ticketCount\":10}");
        await _sut.GetTicketStatsAsync(60);

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/stats/60", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetTicketStatsAsync_defaultsTo30Days()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{}");
        await _sut.GetTicketStatsAsync();
        Assert.Equal("/api/v2/tickets/stats/30", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetTicketStatsForGroupAsync_callsV2GroupStats()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"ticketCount\":3}");
        await _sut.GetTicketStatsForGroupAsync("grp1");

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/stats/group/grp1", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetTicketStatsForUserAsync_callsV2UserStats()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"ticketCount\":7}");
        await _sut.GetTicketStatsForUserAsync("usr1");

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/stats/user/usr1", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetTicketStatsForAssigneeAsync_callsV2AssigneeStats()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"ticketCount\":3,\"closedCount\":1,\"avgResponse\":2}");
        await _sut.GetTicketStatsForAssigneeAsync("usr1");

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/stats/assignee/usr1", LastRequest.RequestUri!.AbsolutePath);
    }

    // -----------------------------------------------------------------
    // CreateTicketAsync result (id + uid)
    // -----------------------------------------------------------------

    [Fact]
    public async Task CreateTicketAsync_parsesIdAndUidFromResponse()
    {
        _handler.SetDefault(HttpStatusCode.OK,
            "{\"success\":true,\"ticket\":{\"_id\":\"abc123\",\"uid\":1234}}");

        var result = await _sut.CreateTicketAsync("Subject", "Issue", null, null, null, null);

        Assert.NotNull(result);
        Assert.Equal("abc123", result!.Id);
        Assert.Equal(1234, result.Uid);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v1/tickets/create", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task CreateTicketAsync_returnsNullOnServerError()
    {
        _handler.SetDefault(HttpStatusCode.BadRequest, "{\"success\":false}");
        var result = await _sut.CreateTicketAsync("Subject", "Issue", null, null, null, null);
        Assert.Null(result);
        Assert.NotNull(_sut.LastError);
    }

    [Fact]
    public async Task CreateTicketAsync_malformedBody_returnsEmptyIdAndZeroUid()
    {
        // Create succeeded but the body is not parseable — still a success,
        // callers just can't chain follow-ups (attachments/checklist).
        _handler.SetDefault(HttpStatusCode.OK, "not json");
        var result = await _sut.CreateTicketAsync("Subject", "Issue", null, null, null, null);
        Assert.NotNull(result);
        Assert.Equal(string.Empty, result!.Id);
        Assert.Equal(0, result.Uid);
    }

    [Fact]
    public async Task CreateTicketAsync_missingUid_returnsZeroUid()
    {
        // Older trudesk without checklist support echoes only _id.
        _handler.SetDefault(HttpStatusCode.OK, "{\"ticket\":{\"_id\":\"abc123\"}}");
        var result = await _sut.CreateTicketAsync("Subject", "Issue", null, null, null, null);
        Assert.NotNull(result);
        Assert.Equal("abc123", result!.Id);
        Assert.Equal(0, result.Uid);
    }

    [Fact]
    public async Task CreateTicketAsync_checklist_ridesAlongInPayload()
    {
        // Template checklists go out with the create itself (trudesk
        // validates `checklist` on the ticketsV2 create) — no follow-up
        // per-item POSTs.
        _handler.SetDefault(HttpStatusCode.OK, "{\"ticket\":{\"_id\":\"abc123\",\"uid\":1}}");

        await _sut.CreateTicketAsync("Subject", "Issue", null, null, null, null,
            checklist: new List<string> { "Fahrzeug prüfen", "Material zählen" });

        Assert.Contains("\"checklist\":[{\"title\":\"Fahrzeug pr", LastBody);
        Assert.Contains("Material z", LastBody);
    }

    [Fact]
    public async Task CreateTicketAsync_emptyChecklist_omitsKey()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"ticket\":{\"_id\":\"abc123\",\"uid\":1}}");

        await _sut.CreateTicketAsync("Subject", "Issue", null, null, null, null,
            checklist: new List<string>());

        Assert.DoesNotContain("checklist", LastBody);
    }

    // -----------------------------------------------------------------
    // Checklist (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task AddChecklistItemAsync_postsToV2ChecklistEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.AddChecklistItemAsync("42", "Buy milk");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/42/checklist", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"title\":\"Buy milk\"", LastBody);
    }

    [Fact]
    public async Task AddChecklistItemAsync_returnsFalseOnEmptyTitle()
    {
        var ok = await _sut.AddChecklistItemAsync("42", "  ");
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_putsToV2ChecklistItemEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.UpdateChecklistItemAsync("42", "item1", completed: true);

        Assert.True(ok);
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/42/checklist/item1", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"completed\":true", LastBody);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_sendsOnlyProvidedFields()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        await _sut.UpdateChecklistItemAsync("42", "item1", title: "Updated");

        Assert.Contains("\"title\":\"Updated\"", LastBody);
        Assert.DoesNotContain("completed", LastBody);
    }

    [Fact]
    public async Task DeleteChecklistItemAsync_deletesV2ChecklistItem()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.DeleteChecklistItemAsync("42", "item1");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/42/checklist/item1", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task DeleteChecklistItemAsync_returnsFalseOnEmptyId()
    {
        var ok = await _sut.DeleteChecklistItemAsync("42", "");
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    // -----------------------------------------------------------------
    // Linked tickets (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task LinkTicketAsync_postsTargetAndTypeToV2LinksEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true}");
        var ok = await _sut.LinkTicketAsync("42", 99, "blocks");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/42/links", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"targetUid\":99", LastBody);
        Assert.Contains("\"linkType\":\"blocks\"", LastBody);
    }

    [Fact]
    public async Task LinkTicketAsync_returnsFalseOnInvalidTarget()
    {
        var ok = await _sut.LinkTicketAsync("42", 0, "related");
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task UnlinkTicketAsync_deletesV2LinkByTargetUid()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.UnlinkTicketAsync("42", 99);

        Assert.True(ok);
        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/42/links/99", LastRequest.RequestUri!.AbsolutePath);
    }

    // -----------------------------------------------------------------
    // Profile picture (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task UploadProfileImageAsync_postsMultipartToV2AndReturnsFilename()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"image\":\"aProfile_u1_abcd1234.jpg\"}");
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var result = await _sut.UploadProfileImageAsync(stream, "avatar.png");

        Assert.Equal("aProfile_u1_abcd1234.jpg", result);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/accounts/profile/picture", LastRequest.RequestUri!.AbsolutePath);
        Assert.StartsWith("multipart/form-data", LastRequest.Content!.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task UploadProfileImageAsync_returnsNullOnFailure()
    {
        _handler.SetDefault(HttpStatusCode.BadRequest, "{\"success\":false}");
        using var stream = new MemoryStream(new byte[] { 1 });
        var result = await _sut.UploadProfileImageAsync(stream, "avatar.png");
        Assert.Null(result);
    }

    [Fact]
    public void BuildUserImageUrl_buildsUploadsUrlFromServerOrigin()
    {
        Assert.Equal("https://host.test/uploads/users/a.jpg", _sut.BuildUserImageUrl("a.jpg"));
        Assert.Null(_sut.BuildUserImageUrl(null));
        Assert.Null(_sut.BuildUserImageUrl("  "));
    }

    // -----------------------------------------------------------------
    // Batch operations (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task BatchDeleteTicketsAsync_sendsDeleteWithIds()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"deleted\":2,\"failed\":0}");
        var (deleted, failed) = await _sut.BatchDeleteTicketsAsync(new[] { "id1", "id2" });

        Assert.Equal(2, deleted);
        Assert.Equal(0, failed);
        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/batch", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"ids\"", LastBody);
        Assert.Contains("id1", LastBody);
    }

    // #219: deleting an already-deleted ticket (404) is idempotent success, so an
    // offline delete isn't retried across the whole backoff schedule and dropped.
    [Fact]
    public async Task DeleteTicketAsync_treats404AsSuccess()
    {
        _handler.RespondTo(HttpMethod.Delete, "/tickets/t1", HttpStatusCode.NotFound);
        var ok = await _sut.DeleteTicketAsync("t1", 1001);
        Assert.True(ok);
    }

    [Fact]
    public async Task BatchDeleteTicketsAsync_returnsZerosOnEmptyInput()
    {
        var (deleted, failed) = await _sut.BatchDeleteTicketsAsync(Array.Empty<string>());
        Assert.Equal(0, deleted);
        Assert.Equal(0, failed);
        Assert.Empty(_handler.Requests);
    }

    // Regression for #192: the request used to be built once and captured in the
    // retry lambda. On a 401+refresh SendWithAutoRefreshAsync re-invokes the
    // lambda, re-sending the same HttpRequestMessage -> InvalidOperationException.
    // Building the request inside the lambda must let the retry succeed.
    [Fact]
    public async Task BatchDeleteTicketsAsync_retriesAfter401WithoutReusingRequest()
    {
        // Build the v2 SUT with an in-memory LocalStorage so TryRefreshTokenAsync's
        // token persistence doesn't NRE against a substitute IJSRuntime (which would
        // make the refresh silently fail and mask the retry).
        var v2 = new TrueDeskApiService(
            new HttpClient(_handler),
            new AppSettings { ApiBaseUrl = "https://host.test/api/v2", ConnectionTimeoutSeconds = 30 },
            new InMemoryLocalStorageService(),
            Substitute.For<IJSRuntime>());
        SetPrivate(v2, "_authToken", "jwt-expired");
        SetPrivate(v2, "_refreshToken", "refresh-1");

        // Refresh succeeds with a fresh token.
        _handler.RespondTo(HttpMethod.Post, "/api/v2/token", HttpStatusCode.OK, "{\"token\":\"jwt-new\"}");

        // First batch DELETE 401s; the retry after refresh succeeds.
        var deleteCalls = 0;
        _handler.RespondTo(
            req => req.Method == HttpMethod.Delete && req.RequestUri!.AbsolutePath.EndsWith("/tickets/batch", StringComparison.Ordinal),
            _ =>
            {
                deleteCalls++;
                return deleteCalls == 1
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"deleted\":2,\"failed\":0}") };
            });

        // Must not throw InvalidOperationException on the retry.
        var (deleted, failed) = await v2.BatchDeleteTicketsAsync(new[] { "a", "b" });

        Assert.Equal(2, deleteCalls);        // retried once
        Assert.Equal(2, deleted);
        Assert.Equal(0, failed);
    }

    // Regression for #314: N concurrent 401s (e.g. LoadReferenceDataAsync's
    // Task.WhenAll over several requests) used to each fire their own
    // POST /token. Harmless in practice (trudesk doesn't rotate the refresh
    // token), but wasteful — verify concurrent callers now share a single
    // in-flight refresh instead of one per caller.
    [Fact]
    public async Task ConcurrentRequests_401ing_shareASingleTokenRefresh()
    {
        var v2 = new TrueDeskApiService(
            new HttpClient(_handler),
            new AppSettings { ApiBaseUrl = "https://host.test/api/v2", ConnectionTimeoutSeconds = 30 },
            new InMemoryLocalStorageService(),
            Substitute.For<IJSRuntime>());
        SetPrivate(v2, "_authToken", "jwt-expired");
        SetPrivate(v2, "_refreshToken", "refresh-1");

        var tokenCalls = 0;
        var refreshed = false;
        _handler.RespondTo(
            req => req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath.EndsWith("/token", StringComparison.Ordinal),
            _ =>
            {
                tokenCalls++;
                refreshed = true;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"token\":\"jwt-new\"}") };
            });
        _handler.RespondTo(
            req => req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath.EndsWith("/assets", StringComparison.Ordinal),
            _ => refreshed
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"assets\":[]}") }
                : new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") });

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => v2.GetAssetsAsync()));

        Assert.Equal(1, tokenCalls); // single-flight: not one refresh per caller
        Assert.All(results, r => Assert.Equal("{\"assets\":[]}", r));
    }

    // -----------------------------------------------------------------
    // WebAuthn / passkey (#205) — always routed through V2BaseUrl
    // regardless of the configured ApiBaseUrl, same convention as Teams/
    // Assets/Templates.
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetWebauthnRegistrationOptionsAsync_returnsOptionsFromServer()
    {
        SetPrivate(_sut, "_authToken", "tok");
        _handler.RespondTo(HttpMethod.Post, "/api/v2/webauthn/register/options", HttpStatusCode.OK,
            "{\"success\":true,\"options\":{\"challenge\":\"c1\",\"rp\":{\"id\":\"host.test\"}}}");

        var options = await _sut.GetWebauthnRegistrationOptionsAsync();

        Assert.NotNull(options);
        Assert.Contains("\"challenge\":\"c1\"", options);
        Assert.Equal("/api/v2/webauthn/register/options", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetWebauthnRegistrationOptionsAsync_returnsNullOnServerError()
    {
        SetPrivate(_sut, "_authToken", "tok");
        _handler.SetDefault(HttpStatusCode.InternalServerError);

        var options = await _sut.GetWebauthnRegistrationOptionsAsync();

        Assert.Null(options);
    }

    [Fact]
    public async Task VerifyWebauthnRegistrationAsync_postsResponseAndDeviceLabel()
    {
        SetPrivate(_sut, "_authToken", "tok");
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true}");

        var ok = await _sut.VerifyWebauthnRegistrationAsync("{\"id\":\"cred-1\"}", "My Laptop");

        Assert.True(ok);
        Assert.Equal("/api/v2/webauthn/register/verify", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"id\":\"cred-1\"", LastBody);
        Assert.Contains("My Laptop", LastBody);
    }

    [Fact]
    public async Task VerifyWebauthnRegistrationAsync_returnsFalseOnServerRejection()
    {
        SetPrivate(_sut, "_authToken", "tok");
        _handler.SetDefault(HttpStatusCode.BadRequest, "{\"success\":false}");

        var ok = await _sut.VerifyWebauthnRegistrationAsync("{\"id\":\"cred-1\"}", null);

        Assert.False(ok);
    }

    [Fact]
    public async Task ListWebauthnCredentialsAsync_parsesCredentialsWithoutKeyMaterial()
    {
        SetPrivate(_sut, "_authToken", "tok");
        _handler.SetDefault(HttpStatusCode.OK,
            "{\"success\":true,\"credentials\":[{\"credentialId\":\"c1\",\"deviceLabel\":\"Phone\"," +
            "\"createdAt\":\"2026-01-01T00:00:00Z\",\"lastUsedAt\":\"2026-02-01T00:00:00Z\"}]}");

        var creds = await _sut.ListWebauthnCredentialsAsync();

        Assert.Single(creds);
        Assert.Equal("c1", creds[0].CredentialId);
        Assert.Equal("Phone", creds[0].DeviceLabel);
    }

    [Fact]
    public async Task ListWebauthnCredentialsAsync_returnsEmptyOnServerError()
    {
        SetPrivate(_sut, "_authToken", "tok");
        _handler.SetDefault(HttpStatusCode.InternalServerError);

        var creds = await _sut.ListWebauthnCredentialsAsync();

        Assert.Empty(creds);
    }

    [Fact]
    public async Task RemoveWebauthnCredentialAsync_deletesByEscapedId()
    {
        SetPrivate(_sut, "_authToken", "tok");
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true}");

        var ok = await _sut.RemoveWebauthnCredentialAsync("cred with spaces");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v2/webauthn/credentials/cred%20with%20spaces", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetWebauthnAuthenticationOptionsAsync_isCalledWithoutAuthHeader()
    {
        // No _authToken set — this is the whole point of a passwordless login.
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"options\":{\"challenge\":\"c2\"}}");

        var options = await _sut.GetWebauthnAuthenticationOptionsAsync("alice");

        Assert.NotNull(options);
        Assert.Null(LastRequest.Headers.Authorization);
        Assert.False(LastRequest.Headers.Contains("accesstoken"));
        Assert.Contains("\"username\":\"alice\"", LastBody);
    }

    private static void SetPrivate(object target, string field, object? value) =>
        target.GetType()
            .GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(target, value);

    // Mimics the WASM upload stream (IBrowserFile.OpenReadStream): readable once,
    // NOT seekable — so a StreamContent reused across the retry throws.
    private sealed class NonSeekableStream : Stream
    {
        private readonly MemoryStream _inner;
        public NonSeekableStream(byte[] data) => _inner = new MemoryStream(data);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _inner.Position; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // Regression for #254: on a 401+refresh retry the multipart content must be
    // rebuilt from a buffer, not reuse a consumed non-seekable stream.
    [Fact]
    public async Task UploadAttachmentAsync_retriesAfter401_withNonSeekableStream()
    {
        var v2 = new TrueDeskApiService(
            new HttpClient(_handler),
            new AppSettings { ApiBaseUrl = "https://host.test/api/v2", ConnectionTimeoutSeconds = 30 },
            new InMemoryLocalStorageService(),
            Substitute.For<IJSRuntime>());
        SetPrivate(v2, "_authToken", "jwt-expired");
        SetPrivate(v2, "_refreshToken", "refresh-1");
        _handler.RespondTo(HttpMethod.Post, "/api/v2/token", HttpStatusCode.OK, "{\"token\":\"jwt-new\"}");

        var uploadCalls = 0;
        _handler.RespondTo(
            req => req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath.EndsWith("/attachments", StringComparison.Ordinal),
            _ =>
            {
                uploadCalls++;
                return uploadCalls == 1
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
            });

        using var stream = new NonSeekableStream(new byte[] { 1, 2, 3, 4, 5 });
        var ok = await v2.UploadAttachmentAsync("t1", stream, "a.bin");

        Assert.True(ok);
        Assert.Equal(2, uploadCalls); // retried without throwing on the reused stream
    }

    [Fact]
    public async Task BatchUpdateTicketsAsync_sendsPutWithBatch()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":3,\"failed\":0}");
        var batch = new[]
        {
            new Dictionary<string, object?> { ["id"] = "t1", ["status"] = "s1" },
            new Dictionary<string, object?> { ["id"] = "t2", ["assignee"] = "u1" }
        };
        var (updated, failed) = await _sut.BatchUpdateTicketsAsync(batch);

        Assert.Equal(3, updated);
        Assert.Equal(0, failed);
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/tickets/batch", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"batch\"", LastBody);
    }

    [Fact]
    public async Task BatchUpdateTicketsAsync_returnsFailureOnServerError()
    {
        _handler.SetDefault(HttpStatusCode.InternalServerError);
        var batch = new[] { new Dictionary<string, object?> { ["id"] = "t1" } };
        var (updated, failed) = await _sut.BatchUpdateTicketsAsync(batch);

        Assert.Equal(0, updated);
        Assert.Equal(1, failed);
    }

    // -----------------------------------------------------------------
    // Profile (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task UpdateProfileAsync_putsToV2ProfileEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.UpdateProfileAsync("Max Mustermann", "Helfer", "0123", "0170");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/accounts/profile", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"fullname\":\"Max Mustermann\"", LastBody);
        Assert.Contains("\"title\":\"Helfer\"", LastBody);
    }

    [Fact]
    public async Task UpdateProfileAsync_returnsFalseOnEmptyName()
    {
        var ok = await _sut.UpdateProfileAsync("  ", null, null, null);
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task UpdatePasswordAsync_postsToV2PasswordEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.UpdatePasswordAsync("old123", "new456", "new456");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/accounts/profile/update-password", LastRequest.RequestUri!.AbsolutePath);
        Assert.Contains("\"currentPassword\":\"old123\"", LastBody);
        Assert.Contains("\"newPassword\":\"new456\"", LastBody);
    }

    [Fact]
    public async Task UpdatePasswordAsync_returnsFalseOnEmptyPassword()
    {
        var ok = await _sut.UpdatePasswordAsync("old", "", "");
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    // -----------------------------------------------------------------
    // Notifications mark-read (trudesk PR #47)
    // -----------------------------------------------------------------

    [Fact]
    public async Task MarkNotificationReadAsync_postsToV2ReadEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK);
        var ok = await _sut.MarkNotificationReadAsync("abc123");

        Assert.True(ok);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/notifications/abc123/read", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task MarkNotificationReadAsync_returnsFalseOnEmptyId()
    {
        var ok = await _sut.MarkNotificationReadAsync("");
        Assert.False(ok);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task MarkNotificationReadAsync_returnsFalseOn404()
    {
        _handler.SetDefault(HttpStatusCode.NotFound);
        var ok = await _sut.MarkNotificationReadAsync("missing");
        Assert.False(ok);
    }

    [Fact]
    public async Task MarkAllNotificationsReadAsync_postsToBulkEndpointAndReturnsCount()
    {
        _handler.SetDefault(HttpStatusCode.OK, "{\"success\":true,\"updated\":7}");
        var count = await _sut.MarkAllNotificationsReadAsync();

        Assert.Equal(7, count);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/notifications/read-all", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task MarkAllNotificationsReadAsync_returnsZeroOnFailure()
    {
        _handler.SetDefault(HttpStatusCode.InternalServerError);
        var count = await _sut.MarkAllNotificationsReadAsync();
        Assert.Equal(0, count);
    }

    // -----------------------------------------------------------------
    // Profile load
    // -----------------------------------------------------------------

    [Fact]
    public async Task GetCurrentUserProfileAsync_parsesSessionUserResponse()
    {
        // The sessionUser handler in trudesk returns the raw user
        // document (no wrapper). The fields we care about:
        var responseJson = """
        {
            "_id":"abc123",
            "username":"hans.mueller",
            "fullname":"Hans Müller",
            "email":"hans@example.de",
            "title":"OV-Helfer",
            "workNumber":"030-12345",
            "mobileNumber":"0170-9876543"
        }
        """;
        _handler.SetDefault(HttpStatusCode.OK, responseJson);

        var profile = await _sut.GetCurrentUserProfileAsync();

        Assert.NotNull(profile);
        Assert.Equal("abc123", profile!.Id);
        Assert.Equal("hans.mueller", profile.Username);
        Assert.Equal("Hans Müller", profile.Fullname);
        Assert.Equal("hans@example.de", profile.Email);
        Assert.Equal("OV-Helfer", profile.Title);
        Assert.Equal("030-12345", profile.WorkNumber);
        Assert.Equal("0170-9876543", profile.MobileNumber);
        Assert.Equal("/api/v2/login", LastRequest.RequestUri!.AbsolutePath);
        Assert.Equal(HttpMethod.Get, LastRequest.Method);
    }

    [Fact]
    public async Task GetCurrentUserProfileAsync_unwrapsWrappedResponse()
    {
        // Defensive: also accept a {"user":{...}} wrapper just in case
        // a future trudesk version changes the response shape.
        _handler.SetDefault(HttpStatusCode.OK,
            """{"success":true,"user":{"username":"x","fullname":"X User"}}""");

        var profile = await _sut.GetCurrentUserProfileAsync();

        Assert.NotNull(profile);
        Assert.Equal("x", profile!.Username);
        Assert.Equal("X User", profile.Fullname);
    }

    [Fact]
    public async Task GetCurrentUserProfileAsync_returnsNullOnError()
    {
        _handler.SetDefault(HttpStatusCode.Unauthorized);

        var profile = await _sut.GetCurrentUserProfileAsync();

        Assert.Null(profile);
    }

    [Fact]
    public async Task GetCurrentUserProfileAsync_handlesMissingFieldsGracefully()
    {
        // A barebones user record (e.g. freshly created via signup).
        // No throws, optional fields come back null/empty.
        _handler.SetDefault(HttpStatusCode.OK,
            """{"_id":"new123","username":"newbie"}""");

        var profile = await _sut.GetCurrentUserProfileAsync();

        Assert.NotNull(profile);
        Assert.Equal("newbie", profile!.Username);
        Assert.Null(profile.Title);
        Assert.Null(profile.WorkNumber);
        Assert.Null(profile.MobileNumber);
    }

    // -----------------------------------------------------------------
    // DSGVO data export (v2)
    // -----------------------------------------------------------------

    [Fact]
    public async Task ExportMyDataAsync_callsV2MeExportEndpoint()
    {
        var exportJson = """{"profile":{"username":"hans"},"tickets":[],"comments":[]}""";
        _handler.SetDefault(HttpStatusCode.OK, exportJson);

        var body = await _sut.ExportMyDataAsync();

        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/accounts/me/export", LastRequest.RequestUri!.AbsolutePath);
        // The body is the file the user saves — it must come back verbatim.
        Assert.Equal(exportJson, body);
    }

    [Fact]
    public async Task ExportMyDataAsync_returnsNullOnError()
    {
        _handler.SetDefault(HttpStatusCode.Unauthorized);
        var body = await _sut.ExportMyDataAsync();
        Assert.Null(body);
    }

    // -----------------------------------------------------------------
    // #privatetickets — Settings toggle backing call
    // -----------------------------------------------------------------

    [Fact]
    public async Task EnablePrivateTicketsAsync_postsV2PrivateGroupEndpoint()
    {
        _handler.SetDefault(HttpStatusCode.OK, """{"success":true,"group":{"_id":"g1","private":true}}""");

        var result = await _sut.EnablePrivateTicketsAsync();

        Assert.True(result);
        Assert.Equal(HttpMethod.Post, LastRequest.Method);
        Assert.Equal("/api/v2/accounts/me/private-group", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task EnablePrivateTicketsAsync_returnsFalseOnError()
    {
        _handler.SetDefault(HttpStatusCode.InternalServerError);
        var result = await _sut.EnablePrivateTicketsAsync();
        Assert.False(result);
    }

    [Fact]
    public async Task GetFavoriteUidsAsync_getsV2Endpoint_andParsesList()
    {
        _handler.SetDefault(HttpStatusCode.OK, """{"success":true,"favorites":[12,7]}""");

        var result = await _sut.GetFavoriteUidsAsync();

        Assert.Equal(new[] { 12, 7 }, result);
        Assert.Equal(HttpMethod.Get, LastRequest.Method);
        Assert.Equal("/api/v2/accounts/me/favorites", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task AddFavoriteAsync_putsUid()
    {
        _handler.SetDefault(HttpStatusCode.OK, """{"success":true,"favorites":[12]}""");

        var result = await _sut.AddFavoriteAsync(12);

        Assert.Equal(new[] { 12 }, result);
        Assert.Equal(HttpMethod.Put, LastRequest.Method);
        Assert.Equal("/api/v2/accounts/me/favorites/12", LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task RemoveFavoriteAsync_deletesUid()
    {
        _handler.SetDefault(HttpStatusCode.OK, """{"success":true,"favorites":[]}""");

        var result = await _sut.RemoveFavoriteAsync(12);

        Assert.NotNull(result);
        Assert.Empty(result!);
        Assert.Equal(HttpMethod.Delete, LastRequest.Method);
        Assert.Equal("/api/v2/accounts/me/favorites/12", LastRequest.RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, """{"success":false,"error":"Forbidden"}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true}""")]
    public async Task AddFavoriteAsync_errorOrMalformedBody_returnsNull(HttpStatusCode status, string body)
    {
        _handler.SetDefault(status, body);
        Assert.Null(await _sut.AddFavoriteAsync(12));
    }
}
