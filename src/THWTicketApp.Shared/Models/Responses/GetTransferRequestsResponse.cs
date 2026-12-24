namespace THWTicketApp.Shared.Models.Responses;

public class GetTransferRequestsResponse
{
    public bool Success { get; set; }
    public List<GroupTransferRequest> TransferRequests { get; set; } = [];
    public int Count { get; set; }
    public int Page { get; set; }
    public int Limit { get; set; }
}
