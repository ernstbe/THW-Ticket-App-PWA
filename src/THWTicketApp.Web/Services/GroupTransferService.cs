using MudBlazor;
using THWTicketApp.Shared.Helpers;
using THWTicketApp.Shared.Models;
using THWTicketApp.Shared.Services;
using THWTicketApp.Web.Components;

namespace THWTicketApp.Web.Services;

/// <summary>
/// UI flows of the group transfer approval (trudesk-thw
/// #group-transfer-approval) shared by the Approvals board and the ticket
/// banner: approve / deny / withdraw dialogs + API calls + snackbars, and the
/// pending-count badge in <see cref="AppStateService"/>. Decisions are
/// online-only; callers disable the buttons offline, the service re-checks.
/// </summary>
public class GroupTransferService
{
    private readonly ITrueDeskApiService _api;
    private readonly IDialogService _dialogs;
    private readonly ISnackbar _snackbar;
    private readonly LocalizationService _l;
    private readonly AppStateService _appState;

    /// <summary>Raised after a decision of this client changed a request.</summary>
    public event Action? Changed;

    public GroupTransferService(ITrueDeskApiService api, IDialogService dialogs, ISnackbar snackbar, LocalizationService l, AppStateService appState)
    {
        _api = api;
        _dialogs = dialogs;
        _snackbar = snackbar;
        _l = l;
        _appState = appState;
    }

    public bool IsSupported => _api.SupportsGroupTransfers;

    public async Task RefreshCountAsync()
    {
        if (!IsSupported) return;
        var count = await _api.GetPendingTransferCountAsync();
        if (count == _appState.PendingTransferCount) return;
        _appState.PendingTransferCount = count;
        _appState.NotifyStateChanged();
    }

    public async Task<bool> ApproveAsync(GroupTransferRequest request)
    {
        if (!EnsureOnline()) return false;
        var parameters = new DialogParameters
        {
            ["ToGroupId"] = request.ToGroup?.Id,
            ["ToGroupName"] = request.ToGroup?.Name ?? string.Empty
        };
        var dialog = await _dialogs.ShowAsync<ApproveTransferDialog>(_l.T("approvals.approve_title"), parameters,
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        var result = await dialog.Result;
        if (result is null || result.Canceled) return false;
        var assigneeId = result.Data as string;

        var outcome = await RunAsync(() => _api.ApproveTransferAsync(request.Id, string.IsNullOrEmpty(assigneeId) ? null : assigneeId));
        return await FinishAsync(outcome, "approvals.approved", assigneeForbiddenOn403: !string.IsNullOrEmpty(assigneeId));
    }

    public async Task<bool> DenyAsync(GroupTransferRequest request)
    {
        if (!EnsureOnline()) return false;
        var dialog = await _dialogs.ShowAsync<DenyTransferDialog>(_l.T("approvals.deny_title"), new DialogParameters(),
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        var result = await dialog.Result;
        if (result is null || result.Canceled || result.Data is not string comment || string.IsNullOrWhiteSpace(comment)) return false;

        var outcome = await RunAsync(() => _api.DenyTransferAsync(request.Id, comment));
        return await FinishAsync(outcome, "approvals.denied");
    }

    public async Task<bool> WithdrawAsync(GroupTransferRequest request)
    {
        if (!EnsureOnline()) return false;
        var parameters = new DialogParameters
        {
            ["Title"] = _l.T("approvals.withdraw_title"),
            ["Message"] = string.Format(_l.T("approvals.withdraw_confirm"), request.ToGroup?.Name),
            ["ConfirmText"] = _l.T("approvals.withdraw"),
            ["CancelText"] = _l.T("common.cancel")
        };
        var dialog = await _dialogs.ShowAsync<ConfirmDialog>(_l.T("approvals.withdraw_title"), parameters);
        var result = await dialog.Result;
        if (result is null || result.Canceled) return false;

        var outcome = await RunAsync(() => _api.WithdrawTransferAsync(request.Id));
        return await FinishAsync(outcome, "approvals.withdrawn");
    }

    private bool EnsureOnline()
    {
        if (_appState.IsOnline) return true;
        _snackbar.Add(_l.T("approvals.offline_hint"), Severity.Warning);
        return false;
    }

    private async Task<TransferDecisionResult?> RunAsync(Func<Task<TransferDecisionResult>> call)
    {
        try
        {
            return await call();
        }
        catch (Exception ex)
        {
            _snackbar.Add(ErrorHelper.Categorize(ex).Message, Severity.Error);
            return null;
        }
    }

    private async Task<bool> FinishAsync(TransferDecisionResult? outcome, string successKey, bool assigneeForbiddenOn403 = false)
    {
        if (outcome is null) return false;
        if (outcome.Success)
        {
            _snackbar.Add(_l.T(successKey), Severity.Success);
            await RefreshCountAsync();
            Changed?.Invoke();
            return true;
        }

        _snackbar.Add(DecisionErrorMessage(outcome.StatusCode, assigneeForbiddenOn403), Severity.Error);
        if (outcome.StatusCode == 409)
        {
            // Somebody else was faster — reload lists/badge so the stale entry goes away.
            await RefreshCountAsync();
            Changed?.Invoke();
        }
        return false;
    }

    internal string DecisionErrorMessage(int statusCode, bool assigneeForbiddenOn403) => statusCode switch
    {
        400 => _l.T("approvals.comment_required"),
        403 => assigneeForbiddenOn403 ? _l.T("approvals.assignee_forbidden") : _l.T("approvals.forbidden"),
        409 => _l.T("approvals.already_decided"),
        _ => _l.T("approvals.action_failed")
    };
}
