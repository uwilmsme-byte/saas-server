using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Usage;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public sealed class UsageAlertService : IUsageAlertService
{
    private readonly ControlPlaneDbContext _db;

    public UsageAlertService(ControlPlaneDbContext db) => _db = db;

    public async Task CheckThresholdsAsync(Guid tenantId, UsageMonthlySummary summary, UsagePolicySnapshot policy, CancellationToken ct = default)
    {
        if (policy.IncludedQuantity <= 0)
        {
            return;
        }

        var percent = summary.ConsumedQuantity / policy.IncludedQuantity * 100m;

        foreach (var threshold in policy.AlertThresholdPercents.OrderBy(t => t))
        {
            if (percent < threshold)
            {
                continue;
            }

            var dedupeKey = threshold.ToString();
            var alreadyRaised = await _db.UsageAlerts.AnyAsync(a =>
                a.TenantId == tenantId && a.ServiceCode == summary.ServiceCode &&
                a.AlertType == UsageAlertType.ThresholdReached &&
                a.PeriodStartUtc == summary.PeriodStartUtc &&
                a.DedupeKey == dedupeKey, ct);

            if (alreadyRaised)
            {
                continue;
            }

            _db.UsageAlerts.Add(new UsageAlert
            {
                TenantId = tenantId,
                ServiceCode = summary.ServiceCode,
                AlertType = UsageAlertType.ThresholdReached,
                Severity = threshold >= 100 ? UsageAlertSeverity.Critical : threshold >= 80 ? UsageAlertSeverity.Warning : UsageAlertSeverity.Info,
                DedupeKey = dedupeKey,
                PeriodStartUtc = summary.PeriodStartUtc,
                Message = $"{summary.ServiceCode} usage reached {percent:F1}% of included quantity ({threshold}% threshold).",
            });
        }

        if (summary.HardLimitQuantity.HasValue && summary.ConsumedQuantity >= summary.HardLimitQuantity.Value)
        {
            var dedupeKey = "hardlimit";
            var alreadyRaised = await _db.UsageAlerts.AnyAsync(a =>
                a.TenantId == tenantId && a.ServiceCode == summary.ServiceCode &&
                a.AlertType == UsageAlertType.HardLimitReached &&
                a.PeriodStartUtc == summary.PeriodStartUtc &&
                a.DedupeKey == dedupeKey, ct);

            if (!alreadyRaised)
            {
                _db.UsageAlerts.Add(new UsageAlert
                {
                    TenantId = tenantId,
                    ServiceCode = summary.ServiceCode,
                    AlertType = UsageAlertType.HardLimitReached,
                    Severity = UsageAlertSeverity.Critical,
                    DedupeKey = dedupeKey,
                    PeriodStartUtc = summary.PeriodStartUtc,
                    Message = $"{summary.ServiceCode} usage reached the hard limit ({summary.HardLimitQuantity.Value}).",
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task RaiseOfflineEmergencyAllowanceExceededAsync(Guid tenantId, Guid? deviceId, string serviceCode, CancellationToken ct = default)
    {
        var today = DateTime.UtcNow.Date;
        var dedupeKey = today.ToString("yyyy-MM-dd");

        var alreadyRaised = await _db.UsageAlerts.AnyAsync(a =>
            a.TenantId == tenantId && a.ServiceCode == serviceCode &&
            a.AlertType == UsageAlertType.OfflineAllowanceExceeded &&
            a.DedupeKey == dedupeKey, ct);

        if (alreadyRaised)
        {
            return;
        }

        _db.UsageAlerts.Add(new UsageAlert
        {
            TenantId = tenantId,
            DeviceId = deviceId,
            ServiceCode = serviceCode,
            AlertType = UsageAlertType.OfflineAllowanceExceeded,
            Severity = UsageAlertSeverity.Warning,
            DedupeKey = dedupeKey,
            Message = $"{serviceCode} offline emergency allowance exceeded while disconnected from Control Plane.",
        });

        await _db.SaveChangesAsync(ct);
    }

    public async Task CheckQueueSyncStaleAsync(Guid tenantId, Guid deviceId, DateTime? lastSyncSuccessAtUtc, TimeSpan staleThreshold, CancellationToken ct = default)
    {
        var isStale = lastSyncSuccessAtUtc is null || DateTime.UtcNow - lastSyncSuccessAtUtc.Value > staleThreshold;
        if (!isStale)
        {
            return;
        }

        var dedupeKey = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");
        var alreadyRaised = await _db.UsageAlerts.AnyAsync(a =>
            a.TenantId == tenantId && a.DeviceId == deviceId &&
            a.AlertType == UsageAlertType.QueueSyncStale &&
            a.DedupeKey == dedupeKey, ct);

        if (alreadyRaised)
        {
            return;
        }

        _db.UsageAlerts.Add(new UsageAlert
        {
            TenantId = tenantId,
            DeviceId = deviceId,
            AlertType = UsageAlertType.QueueSyncStale,
            Severity = UsageAlertSeverity.Warning,
            DedupeKey = dedupeKey,
            Message = $"Device {deviceId} usage queue has not synced successfully in over {staleThreshold.TotalHours:F0}h.",
        });

        await _db.SaveChangesAsync(ct);
    }
}
