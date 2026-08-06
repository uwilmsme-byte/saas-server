using System.Security.Cryptography;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Hubone.Shared.Dto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Infrastructure.Services.Support;

public sealed class DiagnosticRequestService : IDiagnosticRequestService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IArtifactStorage _storage;
    private readonly IAuditLogService _auditLog;
    private readonly ISupportAlertService _alerts;
    private readonly ControlPlaneOptions _options;

    // 병원 승인이 없으면 절대 넘어갈 수 없는 지점 — Collecting/Uploading은 Approved에서만 시작할 수 있다.
    private static readonly Dictionary<DiagnosticRequestStatus, HashSet<DiagnosticRequestStatus>> AllowedTransitions = new()
    {
        [DiagnosticRequestStatus.Requested] = new() { DiagnosticRequestStatus.DeliveredToDevice, DiagnosticRequestStatus.AwaitingClinicApproval, DiagnosticRequestStatus.Cancelled, DiagnosticRequestStatus.Expired },
        [DiagnosticRequestStatus.DeliveredToDevice] = new() { DiagnosticRequestStatus.AwaitingClinicApproval, DiagnosticRequestStatus.Cancelled, DiagnosticRequestStatus.Expired },
        [DiagnosticRequestStatus.AwaitingClinicApproval] = new() { DiagnosticRequestStatus.Approved, DiagnosticRequestStatus.Rejected, DiagnosticRequestStatus.Cancelled, DiagnosticRequestStatus.Expired },
        [DiagnosticRequestStatus.Approved] = new() { DiagnosticRequestStatus.Collecting, DiagnosticRequestStatus.Cancelled, DiagnosticRequestStatus.Expired },
        [DiagnosticRequestStatus.Collecting] = new() { DiagnosticRequestStatus.Uploading, DiagnosticRequestStatus.Failed, DiagnosticRequestStatus.Cancelled },
        [DiagnosticRequestStatus.Uploading] = new() { DiagnosticRequestStatus.Completed, DiagnosticRequestStatus.Failed, DiagnosticRequestStatus.Cancelled },
    };

    public DiagnosticRequestService(
        ControlPlaneDbContext db, IArtifactStorage storage, IAuditLogService auditLog,
        ISupportAlertService alerts, IOptions<ControlPlaneOptions> options)
    {
        _db = db;
        _storage = storage;
        _auditLog = auditLog;
        _alerts = alerts;
        _options = options.Value;
    }

    public async Task<DiagnosticRequest> CreateAsync(CreateDiagnosticRequestInput input, CancellationToken ct = default)
    {
        var profile = await _db.DiagnosticProfiles.FirstOrDefaultAsync(
            p => p.ProfileCode == input.ProfileCode && p.IsActive, ct)
            ?? throw new DiagnosticProfileNotFoundException(input.ProfileCode);

        var request = new DiagnosticRequest
        {
            TenantId = input.TenantId,
            SiteId = input.SiteId,
            DeviceId = input.DeviceId,
            IncidentId = input.IncidentId,
            RequestedByAdminId = input.RequestedByAdminId,
            ProfileCode = profile.ProfileCode,
            ReasonCode = input.ReasonCode,
            MessageToClinic = input.MessageToClinic,
            ExpiresAtUtc = DateTime.UtcNow.AddHours(_options.SupportRequestExpiryHours),
        };

        _db.DiagnosticRequests.Add(request);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, input.RequestedByAdminId, AuditActions.DiagnosticRequestCreated,
            "DiagnosticRequest", request.Id.ToString(), tenantId: input.TenantId, deviceId: input.DeviceId,
            metadata: new { request.ProfileCode, request.ReasonCode }, ct: ct);

        return request;
    }

    public async Task<List<DiagnosticRequest>> GetPendingForDeviceAsync(Guid tenantId, Guid deviceId, CancellationToken ct = default)
    {
        await ExpireStaleAsync(ct);

        var pending = await _db.DiagnosticRequests
            .Where(r => r.TenantId == tenantId && r.DeviceId == deviceId &&
                        (r.Status == DiagnosticRequestStatus.Requested || r.Status == DiagnosticRequestStatus.DeliveredToDevice ||
                         r.Status == DiagnosticRequestStatus.AwaitingClinicApproval || r.Status == DiagnosticRequestStatus.Approved))
            .ToListAsync(ct);

        var justDelivered = pending.Where(r => r.Status == DiagnosticRequestStatus.Requested).ToList();
        foreach (var r in justDelivered)
        {
            r.Status = DiagnosticRequestStatus.DeliveredToDevice;
            r.UpdatedAtUtc = DateTime.UtcNow;
        }
        if (justDelivered.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
        }

        return pending;
    }

    public async Task<DiagnosticRequest> ReportStatusAsync(
        Guid tenantId, Guid deviceId, Guid requestId, DiagnosticRequestStatus newStatus,
        string? decidedBy, string? rejectionReason, string? failureCode, CancellationToken ct = default)
    {
        var request = await LoadOwnedAsync(tenantId, deviceId, requestId, ct);
        EnsureTransitionAllowed(request.Status, newStatus);

        request.Status = newStatus;
        request.UpdatedAtUtc = DateTime.UtcNow;

        if (newStatus is DiagnosticRequestStatus.Approved or DiagnosticRequestStatus.Rejected)
        {
            request.ClinicDecisionAtUtc = DateTime.UtcNow;
            request.ClinicDecisionBy = decidedBy;
        }
        if (newStatus == DiagnosticRequestStatus.Failed)
        {
            request.FailureCode = failureCode;
        }

        await _db.SaveChangesAsync(ct);

        switch (newStatus)
        {
            case DiagnosticRequestStatus.Approved:
                await _auditLog.LogAsync(ActorType.Device, deviceId.ToString(), AuditActions.DiagnosticRequestApproved,
                    "DiagnosticRequest", request.Id.ToString(), tenantId: tenantId, deviceId: deviceId,
                    metadata: new { decidedBy }, ct: ct);
                break;
            case DiagnosticRequestStatus.Rejected:
                await _auditLog.LogAsync(ActorType.Device, deviceId.ToString(), AuditActions.DiagnosticRequestRejected,
                    "DiagnosticRequest", request.Id.ToString(), tenantId: tenantId, deviceId: deviceId,
                    metadata: new { decidedBy, rejectionReason }, ct: ct);
                break;
            case DiagnosticRequestStatus.Failed:
                await _alerts.OnCollectionOrUploadFailedAsync(request, failureCode ?? "UNKNOWN", ct);
                break;
        }

        return request;
    }

    public async Task<DiagnosticUploadUrlResponse> CreateUploadUrlAsync(
        Guid tenantId, Guid deviceId, Guid requestId, long expectedSizeBytes, CancellationToken ct = default)
    {
        var request = await LoadOwnedAsync(tenantId, deviceId, requestId, ct);

        // 핵심 안전장치: Approved가 아니면 업로드 URL 자체를 내주지 않는다 — 승인 전 수집물은 존재할 수 없다.
        if (request.Status != DiagnosticRequestStatus.Approved)
        {
            throw new DiagnosticRequestInvalidStateException(
                $"Diagnostic request {requestId} is {request.Status}; upload URL can only be issued when Approved.");
        }

        var profile = await _db.DiagnosticProfiles.FirstOrDefaultAsync(p => p.ProfileCode == request.ProfileCode, ct)
            ?? throw new DiagnosticProfileNotFoundException(request.ProfileCode);

        if (expectedSizeBytes > profile.MaxBundleSizeBytes)
        {
            await _alerts.OnBundleSizeExceededAsync(request, expectedSizeBytes, profile.MaxBundleSizeBytes, ct);
            throw new DiagnosticRequestInvalidStateException(
                $"Expected bundle size {expectedSizeBytes} exceeds profile max {profile.MaxBundleSizeBytes}.");
        }

        request.Status = DiagnosticRequestStatus.Collecting;
        request.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        var storageKey = _storage.BuildKey("diagnostics", tenantId.ToString(), requestId.ToString(), "bundle.zip");
        var ttl = TimeSpan.FromMinutes(_options.DiagnosticUploadUrlTtlMinutes);
        var uploadUrl = _storage.CreatePresignedUploadUrl(storageKey, ttl);

        return new DiagnosticUploadUrlResponse
        {
            UploadUrl = uploadUrl,
            StorageObjectKey = storageKey,
            UploadUrlExpiresAtUtc = DateTime.UtcNow.Add(ttl),
        };
    }

    public async Task<DiagnosticCompleteResponse> CompleteAsync(
        Guid tenantId, Guid deviceId, Guid requestId, DiagnosticCompleteRequest completion, CancellationToken ct = default)
    {
        var request = await LoadOwnedAsync(tenantId, deviceId, requestId, ct);

        if (request.Status is not (DiagnosticRequestStatus.Collecting or DiagnosticRequestStatus.Uploading))
        {
            throw new DiagnosticRequestInvalidStateException(
                $"Diagnostic request {requestId} is {request.Status}; complete() is only valid from Collecting/Uploading.");
        }

        if (!string.Equals(completion.Outcome, "Succeeded", StringComparison.OrdinalIgnoreCase))
        {
            request.Status = DiagnosticRequestStatus.Failed;
            request.FailureCode = completion.FailureCode ?? "UPLOAD_FAILED";
            request.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            await _alerts.OnCollectionOrUploadFailedAsync(request, request.FailureCode, ct);
            return new DiagnosticCompleteResponse { RequestId = request.Id, Status = request.Status.ToString() };
        }

        if (string.IsNullOrEmpty(completion.StorageObjectKey) || string.IsNullOrEmpty(completion.Sha256))
        {
            throw new DiagnosticRequestInvalidStateException("StorageObjectKey and Sha256 are required for a Succeeded completion.");
        }

        // 체크섬은 서버가 직접 재계산한다 — device가 보고한 값만 믿지 않는다.
        string actualSha256;
        long actualSizeBytes;
        try
        {
            await using var stream = _storage.OpenRead(completion.StorageObjectKey);
            actualSizeBytes = stream.Length;
            actualSha256 = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).ToLowerInvariant();
        }
        catch (Exception)
        {
            request.Status = DiagnosticRequestStatus.Failed;
            request.FailureCode = "BUNDLE_NOT_FOUND";
            request.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            await _alerts.OnCollectionOrUploadFailedAsync(request, "BUNDLE_NOT_FOUND", ct);
            return new DiagnosticCompleteResponse { RequestId = request.Id, Status = request.Status.ToString() };
        }

        if (!string.Equals(actualSha256, completion.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            request.Status = DiagnosticRequestStatus.Failed;
            request.FailureCode = "CHECKSUM_MISMATCH";
            request.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            _storage.Delete(completion.StorageObjectKey); // 검증 실패한 업로드 잔여물은 남기지 않는다.
            await _alerts.OnChecksumVerificationFailedAsync(request, ct);
            return new DiagnosticCompleteResponse { RequestId = request.Id, Status = request.Status.ToString() };
        }

        var profile = await _db.DiagnosticProfiles.FirstOrDefaultAsync(p => p.ProfileCode == request.ProfileCode, ct);
        var retentionDays = profile?.DefaultRetentionDays ?? 7;
        var retentionUntilUtc = DateTime.UtcNow.AddDays(Math.Min(retentionDays, profile?.MaxRetentionDays ?? 30));

        var bundle = new DiagnosticBundle
        {
            DiagnosticRequestId = request.Id,
            TenantId = tenantId,
            DeviceId = deviceId,
            ProfileCode = request.ProfileCode,
            StorageObjectKey = completion.StorageObjectKey,
            Sha256 = actualSha256,
            SizeBytes = actualSizeBytes,
            RedactionPolicyVersion = completion.RedactionPolicyVersion ?? "1.0",
            RedactionSummaryJson = completion.RedactionSummaryJson,
            BundleManifestJson = completion.BundleManifestJson ?? "{}",
            RetentionUntilUtc = retentionUntilUtc,
            Status = DiagnosticBundleStatus.Available,
        };
        _db.DiagnosticBundles.Add(bundle);

        request.Status = DiagnosticRequestStatus.Completed;
        request.CompletedAtUtc = DateTime.UtcNow;
        request.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Device, deviceId.ToString(), AuditActions.DiagnosticBundleUploaded,
            "DiagnosticBundle", bundle.Id.ToString(), tenantId: tenantId, deviceId: deviceId,
            metadata: new { bundle.SizeBytes, bundle.RetentionUntilUtc }, ct: ct);

        return new DiagnosticCompleteResponse { RequestId = request.Id, Status = request.Status.ToString(), RetentionUntilUtc = retentionUntilUtc };
    }

    public async Task<DiagnosticRequest?> CancelAsync(Guid tenantId, Guid requestId, string cancelledBy, CancellationToken ct = default)
    {
        var request = await _db.DiagnosticRequests.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == requestId, ct);
        if (request is null || request.IsTerminal)
        {
            return request;
        }

        request.Status = DiagnosticRequestStatus.Cancelled;
        request.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, cancelledBy, AuditActions.DiagnosticRequestCancelled,
            "DiagnosticRequest", request.Id.ToString(), tenantId: tenantId, deviceId: request.DeviceId, ct: ct);

        return request;
    }

    public async Task<int> ExpireStaleAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var stale = await _db.DiagnosticRequests
            .Where(r => r.ExpiresAtUtc < now &&
                        r.Status != DiagnosticRequestStatus.Completed && r.Status != DiagnosticRequestStatus.Rejected &&
                        r.Status != DiagnosticRequestStatus.Expired && r.Status != DiagnosticRequestStatus.Failed &&
                        r.Status != DiagnosticRequestStatus.Cancelled)
            .ToListAsync(ct);

        foreach (var r in stale)
        {
            r.Status = DiagnosticRequestStatus.Expired;
            r.UpdatedAtUtc = now;
        }
        if (stale.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
            foreach (var r in stale)
            {
                await _alerts.OnRequestExpiredAsync(r, ct);
            }
        }

        return stale.Count;
    }

    public Task<List<DiagnosticRequest>> ListAsync(Guid tenantId, Guid? deviceId, CancellationToken ct = default)
        => _db.DiagnosticRequests
            .Where(r => r.TenantId == tenantId && (deviceId == null || r.DeviceId == deviceId))
            .OrderByDescending(r => r.RequestedAtUtc)
            .ToListAsync(ct);

    public Task<DiagnosticRequest?> GetAsync(Guid tenantId, Guid requestId, CancellationToken ct = default)
        => _db.DiagnosticRequests.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == requestId, ct);

    public Task<DiagnosticBundle?> GetBundleAsync(Guid tenantId, Guid requestId, CancellationToken ct = default)
        => _db.DiagnosticBundles.FirstOrDefaultAsync(b => b.TenantId == tenantId && b.DiagnosticRequestId == requestId, ct);

    private async Task<DiagnosticRequest> LoadOwnedAsync(Guid tenantId, Guid deviceId, Guid requestId, CancellationToken ct)
    {
        var request = await _db.DiagnosticRequests.FirstOrDefaultAsync(
            r => r.Id == requestId && r.TenantId == tenantId && r.DeviceId == deviceId, ct);
        return request ?? throw new DiagnosticRequestNotFoundException(requestId);
    }

    private static void EnsureTransitionAllowed(DiagnosticRequestStatus from, DiagnosticRequestStatus to)
    {
        if (!AllowedTransitions.TryGetValue(from, out var allowed) || !allowed.Contains(to))
        {
            throw new DiagnosticRequestInvalidStateException($"Transition {from} → {to} is not allowed.");
        }
    }
}
