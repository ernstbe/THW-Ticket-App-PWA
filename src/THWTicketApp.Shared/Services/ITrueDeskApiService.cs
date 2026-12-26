using THWTicketApp.Shared.Models;

namespace THWTicketApp.Shared.Services;

public interface ITrueDeskApiService
{
    string? CurrentUsername { get; }
    string? CurrentUserId { get; }
    string? LastError { get; }
    bool IsAuthenticated { get; }

    Task<bool> AuthenticateAsync(string username, string password);
    Task<bool> TryRestoreSessionAsync();
    Task LogoutAsync();

    // WebAuthn / passkey (#205) — server-verified registration and
    // authentication. See TrueDeskApiService for the full contract notes.
    Task<string?> GetWebauthnRegistrationOptionsAsync();
    Task<bool> VerifyWebauthnRegistrationAsync(string credentialResponseJson, string? deviceLabel);
    Task<List<WebauthnCredentialInfo>> ListWebauthnCredentialsAsync();
    Task<bool> RemoveWebauthnCredentialAsync(string credentialId);
    Task<string?> GetWebauthnAuthenticationOptionsAsync(string username);
    Task<bool> VerifyWebauthnAuthenticationAsync(string username, string assertionResponseJson);

    /// <summary>
    /// Fires BEFORE LogoutAsync clears tokens or calls /logout. Listeners can
    /// still make authenticated requests — used to e.g. unregister web-push
    /// subscriptions server-side while we still have a token. Awaited;
    /// exceptions from handlers are swallowed so a flaky listener can't
    /// break logout itself.
    /// </summary>
    event Func<Task>? LoggingOut;

    /// <summary>
    /// True after the server rejected the stored session, until the next login.
    /// The offline cache and queued actions are kept for the same user.
    /// </summary>
    bool SessionExpired { get; }

    /// <summary>Fires once when the server no longer accepts the session.</summary>
    event Action? SessionExpiredDetected;

    /// <summary>Asks the server whether the session is still valid and ends it if not.</summary>
    Task CheckSessionAsync();

    Task<string> GetTicketsAsync();
    Task<string> GetTicketsPagedAsync(int page = 0, int limit = 50);
    Task<string> GetTicketsFilteredAsync(string? status = null, bool? assignedSelf = null, int limit = 1000);
    Task<string> SearchTicketsAsync(string query);
    Task<string> GetTicketAsync(string ticketUid);
    Task<(int StatusCode, string Body)> GetTicketRawAsync(string ticketUid);
    Task<string> AddTicketAsync(string title, string description, string? assigneeId);
    /// <summary>
    /// Creates a ticket and returns its id + uid on success, or null on
    /// failure. Used by AddTicket to chain follow-up calls (attachment
    /// uploads via _id) from the same form submission. Offline queue
    /// replay treats any non-null result as success. On parse trouble the
    /// create still counts as success and returns an empty Id / zero Uid —
    /// callers needing either value must check explicitly.
    /// `checklist` titles ride along in the create payload (trudesk
    /// validates `checklist` on the ticketsV2 create and stores the items
    /// with completed:false).
    /// </summary>
    Task<TicketCreateResult?> CreateTicketAsync(string subject, string? issue, string? typeId, string? priorityId, string? groupId, string? assigneeId, DateTime? dueDate = null, IReadOnlyList<string>? checklist = null, string? ownerId = null);
    /// <summary>
    /// Updates ticket fields. When <paramref name="includeDueDate"/> is true
    /// (default), dueDate is always sent — MinValue goes out as an explicit
    /// null so the server clears the date. Pass false for partial updates
    /// that must leave the server-side due date untouched.
    /// </summary>
    Task<bool> EditTicketAsync(Ticket ticket, bool includeDueDate = true);
    Task<bool> DeleteTicketAsync(string ticketId, int ticketUid);
    Task<bool> UpdateTicketStatusAsync(string ticketId, int ticketUid, string statusId);

    Task<bool> AssignTicketAsync(string ticketId, int ticketUid, string userId);
    Task<bool> ClearTicketAssigneeAsync(string ticketId, int ticketUid);
    /// <summary>
    /// Replaces the whole additionalAssignees array of a ticket. An empty
    /// list clears it. The server de-duplicates and drops the primary
    /// assignee id, so callers don't need to pre-filter.
    /// </summary>
    Task<bool> SetAdditionalAssigneesAsync(string ticketId, int ticketUid, IEnumerable<string> userIds);

    Task<bool> AddCommentAsync(string ticketUid, string ownerId, string newComment);
    Task<bool> AddNoteAsync(string ticketUid, string ownerId, string note);

    Task<bool> UploadAttachmentAsync(string ticketId, Stream fileStream, string fileName, string? contentType = null);
    Task<Stream?> DownloadAttachmentAsync(string attachmentPath);
    string GetAttachmentUrl(string attachmentPath);
    /// <summary>Builds an avatar URL from a trudesk user image filename, or null
    /// when there is no real picture (empty or the defaultProfile placeholder).</summary>
    string? GetUserAvatarUrl(string? image);
    Task<bool> DeleteAttachmentAsync(string ticketId, string attachmentId);

    Task<string> GetStatusesAsync();
    Task<string> GetUsersAsync();
    /// <summary>
    /// Agents that can be set as assignee. With <paramref name="groupId"/> (v2)
    /// the server narrows the list to agents who can see that group — the same
    /// rule it enforces when the assignment is saved.
    /// </summary>
    Task<string> GetAssigneesAsync(string? groupId = null);
    Task<string> GetTicketTypesAsync();
    Task<string> GetTagsAsync();
    Task<string> GetGroupsAsync();

    Task<string> GetTicketsByGroupAsync(string groupId, int page = 0, int limit = 50);
    Task<string> GetOverdueTicketsAsync();
    Task<bool> SubscribeToTicketAsync(string ticketUid, bool subscribe);

    Task<string> GetNotificationsAsync();
    Task<int> GetNotificationCountAsync();
    Task<bool> MarkNotificationReadAsync(string notificationId);
    Task<int> MarkAllNotificationsReadAsync();

    Task<string> GetTicketStatsAsync(int timespan = 30);
    Task<string> GetTicketStatsForGroupAsync(string groupId);
    Task<string> GetTicketStatsForUserAsync(string userId);
    Task<string> GetTicketStatsForAssigneeAsync(string userId);
    Task<string> GetWorkloadStatsAsync();

    // Dashboard (v2)
    Task<string> GetDashboardWidgetsAsync();

    // Recurring Tasks (v2)
    Task<string> GetRecurringTasksAsync();
    Task<string> GetRecurringTaskAsync(string taskId);
    Task<bool> CreateRecurringTaskAsync(Dictionary<string, object?> taskData);
    Task<bool> UpdateRecurringTaskAsync(string taskId, Dictionary<string, object?> taskData);
    Task<bool> DeleteRecurringTaskAsync(string taskId);

    // Assets (v2)
    Task<string> GetAssetsAsync();
    Task<string> GetAssetAsync(string assetId);
    Task<bool> CreateAssetAsync(Dictionary<string, object?> assetData);
    Task<bool> UpdateAssetAsync(string assetId, Dictionary<string, object?> assetData);
    Task<bool> DeleteAssetAsync(string assetId);
    Task<bool> LinkAssetToTicketAsync(string assetId, string ticketUid);

    // Reports (v2). Both endpoints require a query param: handover needs a
    // groupId, sitzung needs an ISO `since` date — omitting them 400s.
    Task<string> GetHandoverReportAsync(string groupId, string format = "json");
    Task<string> GetSitzungReportAsync(string since, string format = "json");

    // Teams (v2)
    Task<string> GetTeamsAsync();
    Task<string> GetTeamAsync(string teamId);
    Task<bool> CreateTeamAsync(Dictionary<string, object?> teamData);
    Task<bool> UpdateTeamAsync(string teamId, Dictionary<string, object?> teamData);
    Task<bool> DeleteTeamAsync(string teamId);

    // Departments (v2)
    Task<string> GetDepartmentsAsync();
    Task<string> GetDepartmentAsync(string departmentId);
    Task<bool> CreateDepartmentAsync(Dictionary<string, object?> departmentData);
    Task<bool> UpdateDepartmentAsync(string departmentId, Dictionary<string, object?> departmentData);
    Task<bool> DeleteDepartmentAsync(string departmentId);

    // Ticket Templates (v2)
    Task<string> GetTicketTemplatesAsync();
    Task<string> GetTicketTemplateAsync(string templateId);
    Task<bool> CreateTicketTemplateAsync(Dictionary<string, object?> templateData);
    Task<bool> UpdateTicketTemplateAsync(string templateId, Dictionary<string, object?> templateData);
    Task<bool> DeleteTicketTemplateAsync(string templateId);

    // Calendar (v2)
    Task<string> GetCalendarEventsAsync(DateTime start, DateTime end);

    // Documents (v2)
    Task<string> GetDocumentsAsync();
    Task<bool> CreateDocumentAsync(string name, string? description, string? category);
    Task<bool> DeleteDocumentAsync(string documentId);

    // Notices (v2)
    Task<string> GetNoticesAsync();
    Task<bool> CreateNoticeAsync(string name, string message, string color, string fontColor);
    Task<bool> ActivateNoticeAsync(string noticeId);
    Task<bool> ClearNoticesAsync();
    Task<bool> DeleteNoticeAsync(string noticeId);

    // Ticket tags — implemented on top of the existing ticket PUT endpoint
    Task<bool> UpdateTicketTagsAsync(string ticketId, int ticketUid, IEnumerable<string> tagIds);
    Task<bool> AddTagToTicketAsync(string ticketId, int ticketUid, string tagId);
    Task<bool> RemoveTagFromTicketAsync(string ticketId, int ticketUid, string tagId);

    // Ticket checklist (v2)
    Task<bool> AddChecklistItemAsync(string ticketUid, string title);
    Task<bool> UpdateChecklistItemAsync(string ticketUid, string itemId, string? title = null, bool? completed = null);
    Task<bool> DeleteChecklistItemAsync(string ticketUid, string itemId);

    // Linked tickets (v2, bidirectional). linkType: "related" | "duplicate" | "blocks".
    Task<bool> LinkTicketAsync(string ticketUid, int targetUid, string linkType);
    Task<bool> UnlinkTicketAsync(string ticketUid, int targetUid);

    // Batch operations (v2)
    Task<(int Deleted, int Failed)> BatchDeleteTicketsAsync(IEnumerable<string> ticketIds);
    Task<(int Updated, int Failed)> BatchUpdateTicketsAsync(IEnumerable<Dictionary<string, object?>> batch);

    // Profile (v2)
    Task<UserProfile?> GetCurrentUserProfileAsync();
    Task<bool> UpdateProfileAsync(string fullname, string? title, string? workNumber, string? mobileNumber);

    /// <summary>
    /// Uploads the authenticated user's avatar (multipart, v2 only). Returns
    /// the new stored image filename on success, or null on failure.
    /// </summary>
    Task<string?> UploadProfileImageAsync(Stream fileStream, string fileName);

    /// <summary>Absolute URL for a user avatar filename, or null when empty.</summary>
    string? BuildUserImageUrl(string? image);

    /// <summary>
    /// Downloads the authenticated user's DSGVO data export (Art. 15) from
    /// the v2-only endpoint GET /accounts/me/export. Returns the raw JSON
    /// document as a string (the body IS the file the user saves), or null
    /// when the request fails.
    /// </summary>
    Task<string?> ExportMyDataAsync();

    /// <summary>
    /// #privatetickets — creates (or re-fetches, idempotent) the caller's
    /// own hidden group via POST /accounts/me/private-group (v2 only).
    /// Backs the Settings "private ticket space" toggle. Returns true once
    /// the group exists server-side.
    /// </summary>
    Task<bool> EnablePrivateTicketsAsync();

    /// <summary>
    /// #favorites — the caller's starred ticket uids, stored per user on the
    /// server (v2 only) so they follow the user across devices. Each call
    /// returns the full list after the change, or null if the request failed.
    /// </summary>
    Task<List<int>?> GetFavoriteUidsAsync();
    Task<List<int>?> AddFavoriteAsync(int ticketUid);
    Task<List<int>?> RemoveFavoriteAsync(int ticketUid);

    /// <summary>
    /// #mailnotify: the user's e-mail notification switches (v2 only).
    /// Update sends only the non-null switches. Both return the settings
    /// after the call, or null if the request failed.
    /// </summary>
    Task<EmailNotificationSettings?> GetEmailNotificationSettingsAsync();
    Task<EmailNotificationSettings?> UpdateEmailNotificationSettingsAsync(bool? personal, bool? newTickets);

    Task<List<SessionInfo>> GetSessionsAsync();
    Task<bool> RevokeSessionAsync(string deviceId);
    Task<bool> RevokeAllOtherSessionsAsync();
    Task<bool> UpdatePasswordAsync(string currentPassword, string newPassword, string confirmPassword);

    // Web Push (v1)
    Task<string?> GetWebPushVapidPublicKeyAsync();
    Task<bool> SubscribeWebPushAsync(string endpoint, string p256dh, string auth, string? deviceId, string? userAgent);
    Task<bool> UnsubscribeWebPushAsync(string endpoint);

    // Bug reports (v1)
    Task<bool> SubmitBugReportAsync(string title, string? description, Dictionary<string, object?>? context);
    Task<List<BugReport>> ListBugReportsAsync();
    Task<bool> SetBugReportResolvedAsync(string id, bool resolved);
    Task<bool> DeleteBugReportAsync(string id);

    /// <summary>
    /// True when the logged-in user has the trudesk "admin" role
    /// (matched via the populated `role.normalized` field on `/api/v1/login`).
    /// Result is cached per session — clears on logout.
    /// </summary>
    Task<bool> IsCurrentUserAdminAsync();

    // Group transfer approval (trudesk-thw #group-transfer-approval, v2 only).
    // SupportsGroupTransfers is false in v1 mode: the feature is hidden there
    // and group changes behave as before.
    bool SupportsGroupTransfers { get; }
    /// <summary>Ids of the groups the caller may move tickets into without an approval (GET /groups?member=true). Null on failure.</summary>
    Task<List<string>?> GetOwnGroupIdsAsync();

    /// <summary>Raw JSON of every group a ticket may be moved to, including foreign ones that need an approval (GET /groups?scope=transfer).</summary>
    Task<string> GetTransferTargetGroupsAsync();
    /// <summary>PUT /tickets/:uid with group + groupTransferReason. Throws HttpRequestException on network failure.</summary>
    Task<GroupChangeResult> RequestGroupTransferAsync(string ticketId, int ticketUid, string groupId, string reason);
    Task<THWTicketApp.Shared.Models.Responses.GetTransferRequestsResponse?> GetTransferRequestsAsync(string box, GroupTransferStatus? status = null, int page = 0, int limit = 50);
    Task<int> GetPendingTransferCountAsync();
    /// <summary>The ticket's pending request, null if there is none (404) or on error.</summary>
    Task<GroupTransferRequest?> GetTicketTransferRequestAsync(int ticketUid);
    /// <summary>All requests of a ticket, newest first (e.g. earlier denials).</summary>
    Task<List<GroupTransferRequest>> GetTicketTransferHistoryAsync(int ticketUid);
    Task<TransferDecisionResult> ApproveTransferAsync(string requestId, string? assigneeId);
    Task<TransferDecisionResult> DenyTransferAsync(string requestId, string comment);
    Task<TransferDecisionResult> WithdrawTransferAsync(string requestId);

    // Public registration (v1)
    Task<string?> GetCaptchaSvgAsync();
    Task<(bool Success, bool Exists, string? Error)> CheckEmailAsync(string email, string captcha);
    Task<(bool Success, string? Error)> RegisterAsync(string username, string fullname, string email, string password, string captcha);

    // Invitation + password-reset links (#invite, v2, unauthenticated).
    // isInvite selects /public/invite vs /public/password-reset.
    /// <summary>Who the link is for, or null when it is invalid, expired or used.</summary>
    Task<(string Fullname, string Username)?> CheckAccountLinkAsync(bool isInvite, string token);
    /// <summary>Sets the password via the link; returns the username to log in with.</summary>
    Task<(bool Success, string? Username, string? Error, bool LinkInvalid)> AcceptAccountLinkAsync(bool isInvite, string token, string password, string passwordConfirm);
    /// <summary>Asks for a reset mail. The server answers the same for unknown addresses.</summary>
    Task<bool> RequestPasswordResetAsync(string email);
}
