namespace THWTicketApp.Shared.Models;

/// <summary>
/// What happened to a group change sent through PUT /tickets/:id.
/// </summary>
public enum GroupChangeOutcome
{
    /// <summary>200: the ticket moved directly (own group or admin).</summary>
    Moved,
    /// <summary>202: the move was filed as transfer request, the group is unchanged.</summary>
    Requested,
    /// <summary>400: the foreign-group move needs a reason.</summary>
    ReasonMissing,
    /// <summary>403: target group not accessible.</summary>
    Forbidden,
    /// <summary>409: another transfer request for the ticket is already pending.</summary>
    AlreadyPending,
    /// <summary>404: the ticket no longer exists.</summary>
    NotFound,
    /// <summary>Any other non-success response.</summary>
    Failed
}

public sealed record GroupChangeResult(GroupChangeOutcome Outcome, GroupTransferRequest? TransferRequest = null, string? Error = null)
{
    public bool IsSuccess => Outcome is GroupChangeOutcome.Moved or GroupChangeOutcome.Requested;
}

/// <summary>Result of approve / deny / withdraw on a transfer request.</summary>
public sealed record TransferDecisionResult(bool Success, int StatusCode, GroupTransferRequest? TransferRequest = null, string? Error = null);
