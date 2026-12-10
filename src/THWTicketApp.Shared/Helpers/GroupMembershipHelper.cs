namespace THWTicketApp.Shared.Helpers;

/// <summary>
/// Client-side pre-filter for the group transfer approval
/// (trudesk-thw #group-transfer-approval). The backend stays authoritative:
/// these helpers only decide which dialog the UI opens.
/// </summary>
public static class GroupMembershipHelper
{
    /// <summary>Requests older than this get an "overdue" marker (server reminds approvers then too).</summary>
    public static readonly TimeSpan ReminderAge = TimeSpan.FromDays(14);

    /// <summary>
    /// True when <paramref name="groupId"/> is one of the caller's own groups
    /// (direct membership incl. the own private group), as delivered by
    /// GET /groups?createable=true.
    /// </summary>
    public static bool IsOwnGroup(string? groupId, IReadOnlyCollection<string>? ownGroupIds) =>
        !string.IsNullOrEmpty(groupId) && ownGroupIds != null && ownGroupIds.Contains(groupId);

    /// <summary>
    /// Whether moving a ticket from <paramref name="currentGroupId"/> to
    /// <paramref name="targetGroupId"/> has to go through a transfer request
    /// instead of a direct move. Never in v1 mode (feature hidden), never for
    /// admins, never for a no-op move.
    /// </summary>
    public static bool RequiresTransferRequest(bool transfersSupported, bool isAdmin, string? currentGroupId, string? targetGroupId, IReadOnlyCollection<string>? ownGroupIds)
    {
        if (!transfersSupported || isAdmin) return false;
        if (string.IsNullOrEmpty(targetGroupId) || targetGroupId == currentGroupId) return false;
        // Own groups unknown (e.g. the lookup failed): let the server decide —
        // it answers 400 without reason, which the UI turns into the dialog.
        if (ownGroupIds == null) return false;
        return !IsOwnGroup(targetGroupId, ownGroupIds);
    }

    /// <summary>
    /// Groups a non-admin may pick when creating a ticket: own groups only.
    /// Admins (or v1 mode, or an unknown own-group list) get the full list.
    /// </summary>
    public static List<T> FilterCreateable<T>(IEnumerable<T> groups, Func<T, string?> idOf, bool transfersSupported, bool isAdmin, IReadOnlyCollection<string>? ownGroupIds)
    {
        var list = groups.ToList();
        if (!transfersSupported || isAdmin || ownGroupIds == null) return list;
        return list.Where(g => IsOwnGroup(idOf(g), ownGroupIds)).ToList();
    }

    public static bool IsOverdue(DateTime createdAtUtc, DateTime nowUtc) =>
        createdAtUtc != DateTime.MinValue && nowUtc - createdAtUtc >= ReminderAge;
}
