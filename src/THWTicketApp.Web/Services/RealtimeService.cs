using Microsoft.JSInterop;
using THWTicketApp.Shared.Services;

namespace THWTicketApp.Web.Services;

public class RealtimeService : IAsyncDisposable
{
    private readonly IJSRuntime _jsRuntime;
    private readonly AppSettings _settings;
    private readonly LocalStorageService _localStorage;
    private readonly THWTicketApp.Shared.Services.ITrueDeskApiService _api;
    private IJSObjectReference? _module;
    private DotNetObjectReference<RealtimeService>? _dotNetRef;

    // Legacy generic event kept for backward compatibility with BrowserNotificationService.
    // (eventName, ticketId = Mongo _id, ticketUid = numeric uid). The uid is
    // carried alongside so notification deep-links can use the int-only route.
    public event Action<string, string, string>? TicketEvent;

    // Strongly-typed per-channel events. Payload: Mongo ticket _id (empty for NotificationUpdate).
    public event Action<string>? TicketCreated;
    public event Action<string>? TicketUpdated;
    public event Action<string>? TicketDeleted;
    public event Action<string>? StatusUpdated;
    public event Action<string>? AssigneeUpdated;
    public event Action<string>? PriorityUpdated;
    public event Action<string>? TypeUpdated;
    public event Action<string>? GroupUpdated;
    public event Action<string>? TagsUpdated;
    public event Action<string>? DuedateUpdated;
    public event Action<string>? AttachmentsUpdated;
    public event Action<string>? CommentNoteChanged;
    public event Action? NotificationUpdate;
    // A group transfer request was filed / decided / withdrawn. Payload: Mongo
    // ticket _id. Drives the approvals badge, the board and the ticket banner.
    public event Action<string>? TransferRequestsChanged;

    // Convenience fan-in for list-style pages that want to refresh on any ticket change.
    public event Action<string>? AnyTicketChanged;

    // Lets pages that mutate notification state (mark read, mark all read)
    // poke the same listeners the Socket.IO "notificationUpdate" event would —
    // the server doesn't emit a socket event on read, so without this the
    // app-bar bell badge stays stale until a new notification arrives or the
    // PWA is hard-reloaded.
    public void RaiseLocalNotificationUpdate() => NotificationUpdate?.Invoke();

    public event Action<bool>? ConnectionStateChanged;
    public bool IsConnected { get; private set; }

    public RealtimeService(IJSRuntime jsRuntime, AppSettings settings, LocalStorageService localStorage, THWTicketApp.Shared.Services.ITrueDeskApiService api)
    {
        _jsRuntime = jsRuntime;
        _settings = settings;
        _localStorage = localStorage;
        _api = api;
        // Tear the socket down on ANY logout path (logout button AND idle-lock,
        // both of which run through ApiService.LogoutAsync's LoggingOut hooks).
        // Otherwise the connection stays open and authenticated as the logged-out
        // user: the previous user keeps receiving events/notifications on a shared
        // device, and the next login opens a duplicate socket (#202).
        _api.LoggingOut += OnLoggingOutAsync;
        _api.SessionExpiredDetected += OnSessionExpired;
    }

    private void OnSessionExpired() => _ = DisconnectAsync();

    private async Task OnLoggingOutAsync()
    {
        try { await DisconnectAsync(); } catch { /* never break logout */ }
    }

    public async Task ConnectAsync()
    {
        try
        {
            if (!_settings.IsConfigured) return;

            var token = await _localStorage.GetItemAsync("auth_token");
            if (string.IsNullOrEmpty(token)) return;
            // The socket server only knows stored access tokens, not JWTs. A
            // passkey session holds a JWT; its refresh token is an access token.
            if (TrueDeskApiService.IsJwt(token))
            {
                var refreshToken = await _localStorage.GetItemAsync("auth_refresh_token");
                if (!string.IsNullOrEmpty(refreshToken)) token = refreshToken;
            }

            _module ??= await _jsRuntime.InvokeAsync<IJSObjectReference>(
                "import", "./js/realtime-interop.js");

            // Dispose any reference from a previous connect — RealtimeService is
            // scoped (≈singleton in WASM) and ConnectAsync can run again on the
            // same instance, which would otherwise leak the old ref (#220).
            _dotNetRef?.Dispose();
            _dotNetRef = DotNetObjectReference.Create(this);
            var serverUrl = _settings.ApiBaseUrl.Replace("/api/v1", "").Replace("/api/v2", "");
            await _module.InvokeAsync<bool>("connect", serverUrl, token, _dotNetRef);
        }
        catch
        {
            // Socket connection is best-effort
        }
    }

    public async Task DisconnectAsync()
    {
        try
        {
            if (_module != null)
                await _module.InvokeVoidAsync("disconnect");
        }
        catch { }
        IsConnected = false;
    }

    [JSInvokable]
    public void OnConnected()
    {
        IsConnected = true;
        ConnectionStateChanged?.Invoke(true);
    }

    [JSInvokable]
    public void OnDisconnected()
    {
        IsConnected = false;
        ConnectionStateChanged?.Invoke(false);
    }

    [JSInvokable]
    public void OnTicketEvent(string eventName, string ticketId, string ticketUid = "")
    {
        ticketId ??= string.Empty;
        ticketUid ??= string.Empty;

        switch (eventName)
        {
            case "ticketCreated":
                TicketCreated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "ticketUpdated":
                TicketUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "ticketDeleted":
                TicketDeleted?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                // Don't fall through to TicketEvent: a deletion carries no uid and
                // an OS notification worded "updated" would be misleading. The
                // AnyTicketChanged fan-in already refreshes the open list/board so
                // the removed ticket disappears (#299).
                return;
            case "statusUpdated":
                StatusUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "assigneeUpdated":
                AssigneeUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "priorityUpdated":
                PriorityUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "typeUpdated":
                TypeUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "groupUpdated":
                GroupUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "tagsUpdated":
                TagsUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "duedateUpdated":
                DuedateUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "attachmentsUpdated":
                AttachmentsUpdated?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "commentNoteAdded":
            case "commentNoteRemoved":
                CommentNoteChanged?.Invoke(ticketId);
                AnyTicketChanged?.Invoke(ticketId);
                break;
            case "transferUpdated":
                TransferRequestsChanged?.Invoke(ticketId);
                // No OS notification: the server already sends a regular
                // notification to the people who have to act.
                return;
            case "notificationUpdate":
                NotificationUpdate?.Invoke();
                // Do NOT fall through to TicketEvent: this is the notification
                // bell-count heartbeat (the backend pushes it to every client
                // every ~5s, with no ticket), and BrowserNotificationService would
                // otherwise pop a generic "Ticket Event" OS notification for it (#255).
                return;
        }

        TicketEvent?.Invoke(eventName, ticketId, ticketUid);
    }

    public async ValueTask DisposeAsync()
    {
        _api.LoggingOut -= OnLoggingOutAsync;
        _api.SessionExpiredDetected -= OnSessionExpired;
        await DisconnectAsync();
        _dotNetRef?.Dispose();
        if (_module != null)
            await _module.DisposeAsync();
    }
}
