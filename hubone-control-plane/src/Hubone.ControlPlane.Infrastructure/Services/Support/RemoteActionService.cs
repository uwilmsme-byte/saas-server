using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Dto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Infrastructure.Services.Support;

public sealed class RemoteActionService : IRemoteActionService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;
    private readonly ISupportAlertService _alerts;
    private readonly ControlPlaneOptions _options;

    // DiagnosticRequest와 동일한 이유(병원 승인 없이는 Executing으로 못 감)로 상태 전이를 화이트리스트한다.
    private static readonly Dictionary<RemoteActionStatus, HashSet<RemoteActionStatus>> AllowedTransitions = new()
    {
        [RemoteActionStatus.Requested] = new() { RemoteActionStatus.DeliveredToDevice, RemoteActionStatus.AwaitingClinicApproval, RemoteActionStatus.Cancelled, RemoteActionStatus.Expired },
        [RemoteActionStatus.DeliveredToDevice] = new() { RemoteActionStatus.AwaitingClinicApproval, RemoteActionStatus.Cancelled, RemoteActionStatus.Expired },
        [RemoteActionStatus.AwaitingClinicApproval] = new() { RemoteActionStatus.Approved, RemoteActionStatus.Rejected, RemoteActionStatus.Cancelled, RemoteActionStatus.Expired },
        [RemoteActionStatus.Approved] = new() { RemoteActionStatus.Executing, RemoteActionStatus.Cancelled, RemoteActionStatus.Expired },
        [RemoteActionStatus.Executing] = new() { RemoteActionStatus.Completed, RemoteActionStatus.Failed, RemoteActionStatus.Cancelled },
    };

    public RemoteActionService(
        ControlPlaneDbContext db, IAuditLogService auditLog, ISupportAlertService alerts, IOptions<ControlPlaneOptions> options)
    {
        _db = db;
        _auditLog = auditLog;
        _alerts = alerts;
        _options = options.Value;
    }

    public async Task<RemoteActionRequest> CreateAsync(CreateRemoteActionInput input, CancellationToken ct = default)
    {
        var action = new RemoteActionRequest
        {
            TenantId = input.TenantId,
            DeviceId = input.DeviceId,
            IncidentId = input.IncidentId,
            ActionCode = input.ActionCode,
            RequestedByAdminId = input.RequestedByAdminId,
            ParametersJson = input.ParametersJson,
            ExpiresAtUtc = DateTime.UtcNow.AddHours(_options.SupportRequestExpiryHours),
        };

        _db.RemoteActionRequests.Add(action);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, input.RequestedByAdminId, AuditActions.RemoteActionRequested,
            "RemoteActionRequest", action.Id.ToString(), tenantId: input.TenantId, deviceId: input.DeviceId,
            metadata: new { action.ActionCode }, ct: ct);

        return action;
    }

    public async Task<List<RemoteActionRequest>> GetPendingForDeviceAsync(Guid tenantId, Guid deviceId, CancellationToken ct = default)
    {
        await ExpireStaleAsync(ct);

        var pending = await _db.RemoteActionRequests
            .Where(a => a.TenantId == tenantId && a.DeviceId == deviceId &&
                        (a.Status == RemoteActionStatus.Requested || a.Status == RemoteActionStatus.DeliveredToDevice ||
                         a.Status == RemoteActionStatus.AwaitingClinicApproval || a.Status == RemoteActionStatus.Approved))
            .ToListAsync(ct);

        var justDelivered = pending.Where(a => a.Status == RemoteActionStatus.Requested).ToList();
        foreach (var a in justDelivered)
        {
            a.Status = RemoteActionStatus.DeliveredToDevice;
            a.UpdatedAtUtc = DateTime.UtcNow;
        }
        if (justDelivered.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
        }

        return pending;
    }

    public async Task<RemoteActionRequest> ReportStatusAsync(
        Guid tenantId, Guid deviceId, Guid actionId, RemoteActionStatus newStatus,
        string? decidedBy, string? rejectionReason, string? failureCode, CancellationToken ct = default)
    {
        var action = await LoadOwnedAsync(tenantId, deviceId, actionId, ct);
        EnsureTransitionAllowed(action.Status, newStatus);

        action.Status = newStatus;
        action.UpdatedAtUtc = DateTime.UtcNow;

        if (newStatus is RemoteActionStatus.Approved or RemoteActionStatus.Rejected)
        {
            action.ClinicDecisionAtUtc = DateTime.UtcNow;
            action.ClinicDecisionBy = decidedBy;
        }
        if (newStatus == RemoteActionStatus.Failed)
        {
            action.FailureCode = failureCode;
        }

        await _db.SaveChangesAsync(ct);

        switch (newStatus)
        {
            case RemoteActionStatus.Approved:
                await _auditLog.LogAsync(ActorType.Device, deviceId.ToString(), AuditActions.RemoteActionApproved,
                    "RemoteActionRequest", action.Id.ToString(), tenantId: tenantId, deviceId: deviceId,
                    metadata: new { decidedBy }, ct: ct);
                break;
            case RemoteActionStatus.Rejected:
                await _auditLog.LogAsync(ActorType.Device, deviceId.ToString(), AuditActions.RemoteActionRejected,
                    "RemoteActionRequest", action.Id.ToString(), tenantId: tenantId, deviceId: deviceId,
                    metadata: new { decidedBy, rejectionReason }, ct: ct);
                break;
            case RemoteActionStatus.Failed:
                await OnFailedAsync(action, failureCode ?? "UNKNOWN", ct);
                break;
        }

        return action;
    }

    public async Task<RemoteActionCompleteResponse> CompleteAsync(
        Guid tenantId, Guid deviceId, Guid actionId, RemoteActionCompleteRequest completion, CancellationToken ct = default)
    {
        var action = await LoadOwnedAsync(tenantId, deviceId, actionId, ct);

        if (action.Status != RemoteActionStatus.Executing)
        {
            throw new RemoteActionInvalidStateException(
                $"Remote action {actionId} is {action.Status}; complete() is only valid from Executing.");
        }

        action.ResultJson = completion.ResultJson;
        action.UpdatedAtUtc = DateTime.UtcNow;
        action.CompletedAtUtc = DateTime.UtcNow;

        if (string.Equals(completion.Outcome, "Succeeded", StringComparison.OrdinalIgnoreCase))
        {
            action.Status = RemoteActionStatus.Completed;
            await _db.SaveChangesAsync(ct);
            await _auditLog.LogAsync(ActorType.Device, deviceId.ToString(), AuditActions.RemoteActionCompleted,
                "RemoteActionRequest", action.Id.ToString(), tenantId: tenantId, deviceId: deviceId, ct: ct);
        }
        else
        {
            action.Status = RemoteActionStatus.Failed;
            action.FailureCode = completion.FailureCode ?? "EXECUTION_FAILED";
            await _db.SaveChangesAsync(ct);
            await OnFailedAsync(action, action.FailureCode, ct);
        }

        return new RemoteActionCompleteResponse { ActionId = action.Id, Status = action.Status.ToString() };
    }

    public async Task<RemoteActionRequest?> CancelAsync(Guid tenantId, Guid actionId, string cancelledBy, CancellationToken ct = default)
    {
        var action = await _db.RemoteActionRequests.FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == actionId, ct);
        if (action is null || action.IsTerminal)
        {
            return action;
        }

        action.Status = RemoteActionStatus.Cancelled;
        action.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, cancelledBy, AuditActions.RemoteActionCancelled,
            "RemoteActionRequest", action.Id.ToString(), tenantId: tenantId, deviceId: action.DeviceId, ct: ct);

        return action;
    }

    public async Task<int> ExpireStaleAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var stale = await _db.RemoteActionRequests
            .Where(a => a.ExpiresAtUtc < now &&
                        a.Status != RemoteActionStatus.Completed && a.Status != RemoteActionStatus.Rejected &&
                        a.Status != RemoteActionStatus.Expired && a.Status != RemoteActionStatus.Failed &&
                        a.Status != RemoteActionStatus.Cancelled)
            .ToListAsync(ct);

        foreach (var a in stale)
        {
            a.Status = RemoteActionStatus.Expired;
            a.UpdatedAtUtc = now;
        }
        if (stale.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
            foreach (var a in stale)
            {
                await _alerts.OnRequestExpiredAsync(a, ct);
            }
        }

        return stale.Count;
    }

    public Task<List<RemoteActionRequest>> ListAsync(Guid tenantId, Guid? deviceId, CancellationToken ct = default)
        => _db.RemoteActionRequests
            .Where(a => a.TenantId == tenantId && (deviceId == null || a.DeviceId == deviceId))
            .OrderByDescending(a => a.RequestedAtUtc)
            .ToListAsync(ct);

    public Task<RemoteActionRequest?> GetAsync(Guid tenantId, Guid actionId, CancellationToken ct = default)
        => _db.RemoteActionRequests.FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == actionId, ct);

    private async Task OnFailedAsync(RemoteActionRequest action, string reasonCode, CancellationToken ct)
    {
        await _alerts.OnRemoteActionExecutionFailedAsync(action, reasonCode, ct);

        var recentFailures = await _db.RemoteActionRequests.CountAsync(a =>
            a.DeviceId == action.DeviceId && a.ActionCode == action.ActionCode && a.Status == RemoteActionStatus.Failed, ct);
        if (recentFailures >= 2)
        {
            await _alerts.OnRemoteActionRepeatedFailureAsync(action.TenantId, action.DeviceId, action.ActionCode.ToString(), recentFailures, ct);
        }
    }

    private async Task<RemoteActionRequest> LoadOwnedAsync(Guid tenantId, Guid deviceId, Guid actionId, CancellationToken ct)
    {
        var action = await _db.RemoteActionRequests.FirstOrDefaultAsync(
            a => a.Id == actionId && a.TenantId == tenantId && a.DeviceId == deviceId, ct);
        return action ?? throw new RemoteActionNotFoundException(actionId);
    }

    private static void EnsureTransitionAllowed(RemoteActionStatus from, RemoteActionStatus to)
    {
        if (!AllowedTransitions.TryGetValue(from, out var allowed) || !allowed.Contains(to))
        {
            throw new RemoteActionInvalidStateException($"Transition {from} → {to} is not allowed.");
        }
    }
}
