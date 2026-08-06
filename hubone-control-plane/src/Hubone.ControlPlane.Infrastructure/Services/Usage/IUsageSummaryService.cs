using Hubone.ControlPlane.Domain.Usage;
using Hubone.Shared.Usage;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public interface IUsageSummaryService
{
    static DateTime GetPeriodStartUtc(DateTime occurredAtUtc)
        => new(occurredAtUtc.Year, occurredAtUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    Task<UsageMonthlySummary> GetOrCreateAsync(Guid tenantId, string serviceCode, DateTime periodStartUtc, UsagePolicySnapshot policy, CancellationToken ct = default);

    /// <summary>확정된(Accepted) 소비량 변화분을 요약에 반영하고 상태(Normal/Warning/LimitReached/Blocked)를 재계산한다.</summary>
    Task<UsageMonthlySummary> ApplyDeltaAsync(Guid tenantId, string serviceCode, DateTime occurredAtUtc, decimal quantityDelta, UsagePolicySnapshot policy, CancellationToken ct = default);

    /// <summary>UsageEvent 원장을 다시 읽어 해당 기간 요약을 완전히 재계산한다(복구/감사용).</summary>
    Task<UsageMonthlySummary> RecalculateAsync(Guid tenantId, string serviceCode, DateTime periodStartUtc, UsagePolicySnapshot policy, CancellationToken ct = default);
}
