namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>
/// 조회 성능을 위한 월별 집계. UsageEvent가 원장(source of truth)이고 이 테이블은 언제든
/// 재계산으로 복구 가능해야 한다(UsageSummaryService.RecalculateAsync).
/// </summary>
public class UsageMonthlySummary
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public required string ServiceCode { get; set; }

    /// <summary>해당 월의 UTC 시작 시각(해당 월 1일 00:00 UTC).</summary>
    public DateTime PeriodStartUtc { get; set; }

    public decimal IncludedQuantity { get; set; }
    public decimal ConsumedQuantity { get; set; }
    public decimal PendingQuantity { get; set; }
    public decimal RemainingQuantity { get; set; }
    public decimal? HardLimitQuantity { get; set; }

    public UsageSummaryStatus Status { get; set; } = UsageSummaryStatus.Normal;

    public DateTime LastCalculatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
