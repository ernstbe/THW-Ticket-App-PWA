namespace THWTicketApp.Shared.Data;

public enum ConflictType
{
    None = 0,
    TicketUpdated,
    StatusChanged,
    TicketDeleted,
    PermissionRevoked,
    // A queued group transfer request hit 409: another request for the
    // ticket is already pending (#group-transfer-approval).
    TransferAlreadyPending
}
