using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Support;

public sealed class SupportAlertService : ISupportAlertService
{
    private readonly ControlPlaneDbContext _db;

    public SupportAlertService(ControlPlaneDbContext db)
    {
        _db = db;
    }

    public Task OnApprovalPendingTooLongAsync(DiagnosticRequest request, CancellationToken ct = default)
        => RaiseAsync(request.TenantId, request.DeviceId, request.Id, null,
            SupportAlertType.ClinicApprovalPending24h, SupportAlertSeverity.Warning,
            $"Diagnostic request {request.Id} for device {request.DeviceId} has been awaiting clinic approval for over 24h.",
            ct, dedupeKey: $"diag:{request.Id}");

    public Task OnApprovalPendingTooLongAsync(RemoteActionRequest action, CancellationToken ct = default)
        => RaiseAsync(action.TenantId, action.DeviceId, null, action.Id,
            SupportAlertType.ClinicApprovalPending24h, SupportAlertSeverity.Warning,
            $"Remote action request {action.Id} ({action.ActionCode}) for device {action.DeviceId} has been awaiting clinic approval for over 24h.",
            ct, dedupeKey: $"action:{action.Id}");

    public Task OnRequestExpiredAsync(DiagnosticRequest request, CancellationToken ct = default)
        => RaiseAsync(request.TenantId, request.DeviceId, request.Id, null,
            SupportAlertType.RequestExpired, SupportAlertSeverity.Info,
            $"Diagnostic request {request.Id} for device {request.DeviceId} expired without completion.",
            ct, dedupeKey: $"diag:{request.Id}");

    public Task OnRequestExpiredAsync(RemoteActionRequest action, CancellationToken ct = default)
        => RaiseAsync(action.TenantId, action.DeviceId, null, action.Id,
            SupportAlertType.RequestExpired, SupportAlertSeverity.Info,
            $"Remote action request {action.Id} ({action.ActionCode}) for device {action.DeviceId} expired without completion.",
            ct, dedupeKey: $"action:{action.Id}");

    public Task OnCollectionOrUploadFailedAsync(DiagnosticRequest request, string reasonCode, CancellationToken ct = default)
        => RaiseAsync(request.TenantId, request.DeviceId, request.Id, null,
            SupportAlertType.CollectionOrUploadFailed, SupportAlertSeverity.Warning,
            $"Diagnostic request {request.Id} for device {request.DeviceId} failed during collection/upload: {reasonCode}.",
            ct, dedupeKey: $"diag:{request.Id}");

    public Task OnChecksumVerificationFailedAsync(DiagnosticRequest request, CancellationToken ct = default)
        => RaiseAsync(request.TenantId, request.DeviceId, request.Id, null,
            SupportAlertType.ChecksumVerificationFailed, SupportAlertSeverity.Critical,
            $"Diagnostic bundle checksum mismatch for request {request.Id}, device {request.DeviceId} — bundle rejected.",
            ct, dedupeKey: $"diag:{request.Id}");

    public Task OnRetentionDeletionFailedAsync(DiagnosticBundle bundle, string reasonCode, CancellationToken ct = default)
        => RaiseAsync(bundle.TenantId, bundle.DeviceId, bundle.DiagnosticRequestId, null,
            SupportAlertType.RetentionDeletionFailed, SupportAlertSeverity.Critical,
            $"Scheduled deletion of expired diagnostic bundle {bundle.Id} failed: {reasonCode}.",
            ct, dedupeKey: $"bundle:{bundle.Id}");

    public Task OnBundleSizeExceededAsync(DiagnosticRequest request, long actualSizeBytes, long maxSizeBytes, CancellationToken ct = default)
        => RaiseAsync(request.TenantId, request.DeviceId, request.Id, null,
            SupportAlertType.BundleSizeExceeded, SupportAlertSeverity.Warning,
            $"Diagnostic bundle for request {request.Id} exceeded max size ({actualSizeBytes} > {maxSizeBytes} bytes).",
            ct, dedupeKey: $"diag:{request.Id}");

    public Task OnRedactionViolationDetectedAsync(DiagnosticRequest request, string detailSafe, CancellationToken ct = default)
        => RaiseAsync(request.TenantId, request.DeviceId, request.Id, null,
            SupportAlertType.RedactionViolationDetected, SupportAlertSeverity.Critical,
            $"Redaction policy violation detected for request {request.Id}: {detailSafe}.",
            ct, dedupeKey: $"diag:{request.Id}");

    public Task OnRemoteActionExecutionFailedAsync(RemoteActionRequest action, string reasonCode, CancellationToken ct = default)
        => RaiseAsync(action.TenantId, action.DeviceId, null, action.Id,
            SupportAlertType.RemoteActionExecutionFailed, SupportAlertSeverity.Warning,
            $"Remote action {action.Id} ({action.ActionCode}) failed on device {action.DeviceId}: {reasonCode}.",
            ct, dedupeKey: $"action:{action.Id}");

    public Task OnRemoteActionRepeatedFailureAsync(Guid tenantId, Guid deviceId, string actionCode, int failureCount, CancellationToken ct = default)
        => RaiseAsync(tenantId, deviceId, null, null,
            SupportAlertType.RemoteActionRepeatedFailure, SupportAlertSeverity.Critical,
            $"Remote action {actionCode} has failed {failureCount} times on device {deviceId}.",
            ct, dedupeKey: $"repeated:{deviceId}:{actionCode}");

    private async Task RaiseAsync(
        Guid tenantId, Guid? deviceId, Guid? diagnosticRequestId, Guid? remoteActionRequestId,
        SupportAlertType type, SupportAlertSeverity severity, string message, CancellationToken ct, string dedupeKey)
    {
        var alreadyRaised = await _db.SupportAlerts.AnyAsync(a =>
            a.TenantId == tenantId && a.AlertType == type && a.DedupeKey == dedupeKey, ct);
        if (alreadyRaised)
        {
            return;
        }

        _db.SupportAlerts.Add(new SupportAlert
        {
            TenantId = tenantId,
            DeviceId = deviceId,
            DiagnosticRequestId = diagnosticRequestId,
            RemoteActionRequestId = remoteActionRequestId,
            AlertType = type,
            Severity = severity,
            DedupeKey = dedupeKey,
            Message = message,
        });
        await _db.SaveChangesAsync(ct);
    }
}
