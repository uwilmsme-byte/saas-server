using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hubone.ControlPlane.Infrastructure.Services.Support;

public sealed class BundleCleanupService : IBundleCleanupService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IArtifactStorage _storage;
    private readonly IAuditLogService _auditLog;
    private readonly ISupportAlertService _alerts;
    private readonly ILogger<BundleCleanupService> _logger;

    public BundleCleanupService(
        ControlPlaneDbContext db, IArtifactStorage storage, IAuditLogService auditLog,
        ISupportAlertService alerts, ILogger<BundleCleanupService> logger)
    {
        _db = db;
        _storage = storage;
        _auditLog = auditLog;
        _alerts = alerts;
        _logger = logger;
    }

    public async Task<(int Considered, int Deleted, int Failed)> CleanupExpiredBundlesAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var expired = await _db.DiagnosticBundles
            .Where(b => b.Status == DiagnosticBundleStatus.Available && b.RetentionUntilUtc < now)
            .ToListAsync(ct);

        var deleted = 0;
        var failed = 0;

        foreach (var bundle in expired)
        {
            try
            {
                _storage.Delete(bundle.StorageObjectKey);
                bundle.Status = DiagnosticBundleStatus.Deleted;
                bundle.UpdatedAtUtc = now;

                _db.DiagnosticBundleAccessLogs.Add(new DiagnosticBundleAccessLog
                {
                    DiagnosticBundleId = bundle.Id,
                    ActorType = ActorType.System,
                    ActorId = "retention-cleanup",
                    Action = DiagnosticAccessAction.Deleted,
                });

                await _db.SaveChangesAsync(ct);

                await _auditLog.LogAsync(ActorType.System, "retention-cleanup", AuditActions.DiagnosticBundleDeleted,
                    "DiagnosticBundle", bundle.Id.ToString(), tenantId: bundle.TenantId, deviceId: bundle.DeviceId,
                    metadata: new { Reason = "RetentionExpired", bundle.RetentionUntilUtc }, ct: ct);

                deleted++;
            }
            catch (Exception ex)
            {
                // 삭제 실패 시 상태는 Available로 남겨둔다 — 다음 주기에 다시 시도하고, 지금은 Critical 알림만 낸다.
                _logger.LogError(ex, "Failed to delete expired diagnostic bundle {BundleId}", bundle.Id);
                await _alerts.OnRetentionDeletionFailedAsync(bundle, ex.GetType().Name, ct);
                failed++;
            }
        }

        return (expired.Count, deleted, failed);
    }
}
