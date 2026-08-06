using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

public sealed class UpdateAlertService : IUpdateAlertService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public UpdateAlertService(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    public async Task OnAttemptCompletedAsync(DeviceUpdateAttempt attempt, Guid tenantId, CancellationToken ct = default)
    {
        switch (attempt.Status)
        {
            case UpdateAttemptStatus.RolledBack:
                await RaiseAsync(tenantId, attempt.DeviceId, attempt.Id, UpdateAlertType.AutoRollback, UpdateAlertSeverity.Warning,
                    $"Device {attempt.DeviceId} automatically rolled back from {attempt.TargetVersion} to {attempt.FromVersion}: {attempt.RollbackReason}", ct);
                await _auditLog.LogAsync(ActorType.Device, attempt.DeviceId.ToString(), AuditActions.UpdateAttemptRolledBack,
                    "DeviceUpdateAttempt", attempt.Id.ToString(), tenantId: tenantId, deviceId: attempt.DeviceId,
                    metadata: new { attempt.FromVersion, attempt.TargetVersion, attempt.RollbackReason }, ct: ct);
                break;

            case UpdateAttemptStatus.Failed when attempt.ErrorCode == "ROLLBACK_HEALTHCHECK_FAILED":
                await RaiseAsync(tenantId, attempt.DeviceId, attempt.Id, UpdateAlertType.RollbackFailed, UpdateAlertSeverity.Critical,
                    $"Device {attempt.DeviceId} failed to recover after rollback — HUBONE service may be down. Manual intervention required.", ct);
                await _auditLog.LogAsync(ActorType.Device, attempt.DeviceId.ToString(), AuditActions.UpdateAttemptFailed,
                    "DeviceUpdateAttempt", attempt.Id.ToString(), tenantId: tenantId, deviceId: attempt.DeviceId,
                    metadata: new { attempt.ErrorCode, attempt.ErrorMessageSafe }, ct: ct);
                break;

            case UpdateAttemptStatus.Failed:
                await _auditLog.LogAsync(ActorType.Device, attempt.DeviceId.ToString(), AuditActions.UpdateAttemptFailed,
                    "DeviceUpdateAttempt", attempt.Id.ToString(), tenantId: tenantId, deviceId: attempt.DeviceId,
                    metadata: new { attempt.ErrorCode, attempt.ErrorMessageSafe }, ct: ct);

                var recentFailures = await _db.DeviceUpdateAttempts.CountAsync(a =>
                    a.DeviceId == attempt.DeviceId && a.TargetVersion == attempt.TargetVersion &&
                    a.Status == UpdateAttemptStatus.Failed, ct);
                if (recentFailures >= 2)
                {
                    await RaiseAsync(tenantId, attempt.DeviceId, null, UpdateAlertType.RepeatedFailure, UpdateAlertSeverity.Critical,
                        $"Device {attempt.DeviceId} has failed to update to {attempt.TargetVersion} {recentFailures} times.", ct,
                        dedupeKey: $"{attempt.DeviceId}:{attempt.TargetVersion}");
                }
                break;
        }
    }

    public Task OnPreflightFailedAsync(DeviceUpdateAttempt attempt, Guid tenantId, CancellationToken ct = default)
        => RaiseAsync(tenantId, attempt.DeviceId, attempt.Id, UpdateAlertType.PreflightFailed, UpdateAlertSeverity.Warning,
            $"Device {attempt.DeviceId} preflight check failed before installing {attempt.TargetVersion}: {attempt.ErrorCode}", ct);

    public Task OnBackupFailedAsync(DeviceUpdateAttempt attempt, Guid tenantId, CancellationToken ct = default)
        => RaiseAsync(tenantId, attempt.DeviceId, attempt.Id, UpdateAlertType.BackupFailed, UpdateAlertSeverity.Critical,
            $"Device {attempt.DeviceId} backup failed before installing {attempt.TargetVersion} — update aborted.", ct);

    public Task OnDeferredTooLongAsync(Guid tenantId, Guid deviceId, int deferralDays, CancellationToken ct = default)
        => RaiseAsync(tenantId, deviceId, null, UpdateAlertType.DeferredTooLong, UpdateAlertSeverity.Warning,
            $"Device {deviceId} has deferred an update for {deferralDays} days due to active calls / missed windows.", ct,
            dedupeKey: $"{deviceId}:{DateTime.UtcNow:yyyy-MM-dd}");

    public Task OnWithdrawnReleaseStillInstalledAsync(Guid tenantId, Guid deviceId, string version, CancellationToken ct = default)
        => RaiseAsync(tenantId, deviceId, null, UpdateAlertType.WithdrawnReleaseStillInstalled, UpdateAlertSeverity.Warning,
            $"Device {deviceId} is still running withdrawn version {version}.", ct,
            dedupeKey: $"{deviceId}:{version}");

    private async Task RaiseAsync(
        Guid tenantId, Guid? deviceId, Guid? attemptId, UpdateAlertType type, UpdateAlertSeverity severity,
        string message, CancellationToken ct, string? dedupeKey = null)
    {
        dedupeKey ??= attemptId?.ToString() ?? deviceId?.ToString();

        var alreadyRaised = await _db.UpdateAlerts.AnyAsync(a =>
            a.TenantId == tenantId && a.AlertType == type && a.DedupeKey == dedupeKey, ct);
        if (alreadyRaised)
        {
            return;
        }

        _db.UpdateAlerts.Add(new UpdateAlert
        {
            TenantId = tenantId,
            DeviceId = deviceId,
            DeviceUpdateAttemptId = attemptId,
            AlertType = type,
            Severity = severity,
            DedupeKey = dedupeKey,
            Message = message,
        });
        await _db.SaveChangesAsync(ct);
    }
}
