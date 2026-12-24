using System.Text.Json.Serialization;
using THWTicketApp.Shared.Helpers;

namespace THWTicketApp.Shared.Models;

/// <summary>
/// Status of a <see cref="GroupTransferRequest"/> (trudesk-thw
/// #group-transfer-approval). The server sends lower-case strings.
/// </summary>
public enum GroupTransferStatus
{
    Unknown = 0,
    Pending,
    Approved,
    Denied,
    Withdrawn
}

/// <summary>
/// Request to move a ticket into a group the requester is not a member of.
/// Filed by PUT /tickets/:uid (answered with 202) and decided by the target
/// group's agents/admins via /api/v2/transfer-requests.
/// </summary>
public class GroupTransferRequest
{
    [JsonPropertyName("_id")]
    public string Id { get; set; } = string.Empty;
    public TransferTicketRef? Ticket { get; set; }
    public TransferGroupRef? FromGroup { get; set; }
    public TransferGroupRef? ToGroup { get; set; }
    public TransferUserRef? RequestedBy { get; set; }
    public string? Reason { get; set; }
    [JsonPropertyName("status")]
    public string? StatusRaw { get; set; }
    public TransferUserRef? DecidedBy { get; set; }
    [JsonConverter(typeof(TolerantNullableDateTimeConverter))]
    public DateTime? DecidedAt { get; set; }
    public string? DecisionComment { get; set; }
    public TransferUserRef? NewAssignee { get; set; }
    [JsonConverter(typeof(TolerantDateTimeConverter))]
    public DateTime CreatedAt { get; set; }
    public List<TransferDenial> PreviousDenials { get; set; } = [];
    /// <summary>Server-computed: pending and the caller is an approver of the target group.</summary>
    [JsonConverter(typeof(TolerantBoolConverter))]
    public bool CanDecide { get; set; }
    /// <summary>Server-computed: pending and the caller filed it.</summary>
    [JsonConverter(typeof(TolerantBoolConverter))]
    public bool CanWithdraw { get; set; }

    [JsonIgnore]
    public GroupTransferStatus Status => ParseStatus(StatusRaw);

    [JsonIgnore]
    public bool IsPending => Status == GroupTransferStatus.Pending;

    public static GroupTransferStatus ParseStatus(string? raw) => raw?.ToLowerInvariant() switch
    {
        "pending" => GroupTransferStatus.Pending,
        "approved" => GroupTransferStatus.Approved,
        "denied" => GroupTransferStatus.Denied,
        "withdrawn" => GroupTransferStatus.Withdrawn,
        _ => GroupTransferStatus.Unknown
    };

    public static string ToQueryValue(GroupTransferStatus status) => status switch
    {
        GroupTransferStatus.Pending => "pending",
        GroupTransferStatus.Approved => "approved",
        GroupTransferStatus.Denied => "denied",
        GroupTransferStatus.Withdrawn => "withdrawn",
        _ => string.Empty
    };
}

public class TransferTicketRef
{
    [JsonPropertyName("_id")]
    public string? Id { get; set; }
    [JsonConverter(typeof(TolerantIntConverter))]
    public int Uid { get; set; }
    public string? Subject { get; set; }
}

/// <summary>
/// Populated group of a request. Not <see cref="PopulatedRef"/>: that one
/// writes only the id back, and the board caches requests for offline display.
/// </summary>
public class TransferGroupRef
{
    [JsonPropertyName("_id")]
    public string? Id { get; set; }
    public string? Name { get; set; }
}

public class TransferUserRef
{
    [JsonPropertyName("_id")]
    public string? Id { get; set; }
    public string? Username { get; set; }
    public string? Fullname { get; set; }

    [JsonIgnore]
    public string DisplayName => !string.IsNullOrWhiteSpace(Fullname) ? Fullname! : Username ?? string.Empty;
}

/// <summary>An earlier denied request of the same ticket to the same target group.</summary>
public class TransferDenial
{
    [JsonPropertyName("_id")]
    public string? Id { get; set; }
    public string? Reason { get; set; }
    public string? DecisionComment { get; set; }
    public TransferUserRef? DecidedBy { get; set; }
    [JsonConverter(typeof(TolerantNullableDateTimeConverter))]
    public DateTime? DecidedAt { get; set; }
    public TransferUserRef? RequestedBy { get; set; }
}
