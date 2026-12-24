using THWTicketApp.Shared.Data;

namespace THWTicketApp.Shared.Services;

public interface ISyncService
{
    event Action<int>? PendingCountChanged;
    event Action<PendingAction>? ConflictDetected;

    Task<int> GetPendingCountAsync();

    Task EnqueueCommentAsync(string ticketId, int ticketUid, string ownerId, string comment, DateTime? ticketUpdatedAt = null);
    Task EnqueueNoteAsync(string ticketId, int ticketUid, string ownerId, string note, DateTime? ticketUpdatedAt = null);
    Task EnqueueCreateTicketAsync(string subject, string? issue, string? typeId, string? priorityId, string? groupId, string? assigneeId, DateTime? dueDate = null, IReadOnlyList<string>? checklist = null);
    Task EnqueueAssignAsync(string ticketId, int ticketUid, string userId, DateTime? ticketUpdatedAt = null);
    Task EnqueueClearAssigneeAsync(string ticketId, int ticketUid, DateTime? ticketUpdatedAt = null);
    Task EnqueueSetAdditionalAssigneesAsync(string ticketId, int ticketUid, IEnumerable<string> userIds, DateTime? ticketUpdatedAt = null);
    Task EnqueueStatusAsync(string ticketId, int ticketUid, string statusId, DateTime? ticketUpdatedAt = null);
    /// <summary>
    /// Queues a partial ticket update. <paramref name="dueDate"/> null means
    /// "due date unchanged" — pass <paramref name="dueDateCleared"/>=true to
    /// queue an explicit removal of the due date instead.
    /// </summary>
    Task EnqueueUpdateTicketFieldsAsync(string ticketId, int ticketUid, string? subject, string? issue, string? priorityId, string? typeId, string? groupId, DateTime? dueDate, DateTime? ticketUpdatedAt = null, bool dueDateCleared = false);
    /// <summary>
    /// Queues a transfer request (move into a foreign group, needs approval
    /// by the target group; #group-transfer-approval). The local cache keeps
    /// the current group — the move only happens once the request is approved.
    /// </summary>
    Task EnqueueRequestGroupTransferAsync(string ticketId, int ticketUid, string groupId, string reason, DateTime? ticketUpdatedAt = null);
    /// <summary>Target group id of a queued, not yet sent transfer request for the ticket, else null.</summary>
    Task<string?> GetQueuedGroupTransferAsync(int ticketUid);
    Task EnqueueDeleteTicketAsync(string ticketId, int ticketUid, DateTime? ticketUpdatedAt = null);
    Task EnqueueUploadAttachmentAsync(string ticketId, int ticketUid, string fileName, byte[] fileContent, string contentType, DateTime? ticketUpdatedAt = null);
    Task EnqueueAddTagAsync(string ticketId, int ticketUid, string tagId, DateTime? ticketUpdatedAt = null);
    Task EnqueueRemoveTagAsync(string ticketId, int ticketUid, string tagId, DateTime? ticketUpdatedAt = null);

    Task<bool> SyncPendingActionsAsync();
    Task<bool> ForceApplyAsync(int actionId);
    Task DiscardActionAsync(int actionId);
    Task<List<PendingAction>> GetConflictedActionsAsync();

    // Offline read-cache for the ticket list / dashboard / kanban. Stores the raw
    // server ticket array (keyed by _id) so those pages can fall back to the last
    // snapshot when the network is unavailable.
    Task CacheTicketsAsync(string ticketsJson);
    Task<string> GetCachedTicketsAsync();
    Task<string?> GetLastCacheTimeAsync();

    /// <summary>
    /// Fetches a ticket's current server <c>updated</c> timestamp, used to refresh
    /// a page's conflict baseline right after it applies an online change. Returns
    /// null on any network/parse failure.
    /// </summary>
    Task<DateTime?> GetServerUpdatedAsync(int ticketUid);
}
