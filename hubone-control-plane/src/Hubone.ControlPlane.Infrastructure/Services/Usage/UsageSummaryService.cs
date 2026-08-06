using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Usage;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public sealed class UsageSummaryService : IUsageSummaryService
{
    private readonly ControlPlaneDbContext _db;

    public UsageSummaryService(ControlPlaneDbContext db) => _db = db;

    public async Task<UsageMonthlySummary> GetOrCreateAsync(
        Guid tenantId, string serviceCode, DateTime periodStartUtc, UsagePolicySnapshot policy, CancellationToken ct = default)
    {
        var existing = await _db.UsageMonthlySummaries
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ServiceCode == serviceCode && s.PeriodStartUtc == periodStartUtc, ct);
        if (existing is not null)
        {
            return existing;
        }

        var created = new UsageMonthlySummary
        {
            TenantId = tenantId,
            ServiceCode = serviceCode,
            PeriodStartUtc = periodStartUtc,
            IncludedQuantity = policy.IncludedQuantity,
            ConsumedQuantity = 0,
            PendingQuantity = 0,
            RemainingQuantity = policy.IncludedQuantity,
            HardLimitQuantity = policy.HardLimitQuantity,
            Status = UsageSummaryStatus.Normal,
        };
        _db.UsageMonthlySummaries.Add(created);
        await _db.SaveChangesAsync(ct);
        return created;
    }

    public async Task<UsageMonthlySummary> ApplyDeltaAsync(
        Guid tenantId, string serviceCode, DateTime occurredAtUtc, decimal quantityDelta, UsagePolicySnapshot policy, CancellationToken ct = default)
    {
        var periodStart = IUsageSummaryService.GetPeriodStartUtc(occurredAtUtc);
        var summary = await GetOrCreateAsync(tenantId, serviceCode, periodStart, policy, ct);

        summary.ConsumedQuantity += quantityDelta;
        summary.IncludedQuantity = policy.IncludedQuantity; // 정책이 바뀌었을 수 있으므로 매번 최신화
        summary.HardLimitQuantity = policy.HardLimitQuantity;
        summary.RemainingQuantity = summary.IncludedQuantity - summary.ConsumedQuantity;
        summary.Status = ComputeStatus(summary, policy);
        summary.LastCalculatedAtUtc = DateTime.UtcNow;
        summary.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return summary;
    }

    public async Task<UsageMonthlySummary> RecalculateAsync(
        Guid tenantId, string serviceCode, DateTime periodStartUtc, UsagePolicySnapshot policy, CancellationToken ct = default)
    {
        var periodEndExclusive = periodStartUtc.AddMonths(1);

        var consumed = await _db.UsageEvents
            .Where(e => e.TenantId == tenantId && e.ServiceCode == serviceCode
                && e.OccurredAtUtc >= periodStartUtc && e.OccurredAtUtc < periodEndExclusive
                && e.Status == UsageEventStatus.Accepted)
            .SumAsync(e => (decimal?)e.Quantity, ct) ?? 0;

        var pending = await _db.UsageEvents
            .Where(e => e.TenantId == tenantId && e.ServiceCode == serviceCode
                && e.OccurredAtUtc >= periodStartUtc && e.OccurredAtUtc < periodEndExclusive
                && e.Status == UsageEventStatus.Pending)
            .SumAsync(e => (decimal?)e.Quantity, ct) ?? 0;

        var summary = await GetOrCreateAsync(tenantId, serviceCode, periodStartUtc, policy, ct);
        summary.ConsumedQuantity = consumed;
        summary.PendingQuantity = pending;
        summary.IncludedQuantity = policy.IncludedQuantity;
        summary.HardLimitQuantity = policy.HardLimitQuantity;
        summary.RemainingQuantity = summary.IncludedQuantity - summary.ConsumedQuantity;
        summary.Status = ComputeStatus(summary, policy);
        summary.LastCalculatedAtUtc = DateTime.UtcNow;
        summary.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return summary;
    }

    private static UsageSummaryStatus ComputeStatus(UsageMonthlySummary summary, UsagePolicySnapshot policy)
    {
        if (summary.HardLimitQuantity.HasValue && summary.ConsumedQuantity >= summary.HardLimitQuantity.Value)
        {
            return UsageSummaryStatus.Blocked;
        }
        if (summary.ConsumedQuantity >= summary.IncludedQuantity && summary.IncludedQuantity > 0)
        {
            return UsageSummaryStatus.LimitReached;
        }
        if (policy.IncludedQuantity > 0)
        {
            var percent = summary.ConsumedQuantity / policy.IncludedQuantity * 100;
            var warnThreshold = policy.AlertThresholdPercents.Where(t => t < 100).DefaultIfEmpty(80).Min();
            if (percent >= warnThreshold)
            {
                return UsageSummaryStatus.Warning;
            }
        }
        return UsageSummaryStatus.Normal;
    }
}
