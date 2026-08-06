namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>Plan(구독 등급) 단위 기본 포함량/정책. 개별 병원 override는 TenantUsagePolicy가 담당.</summary>
public class UsagePlanAllowance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string PlanCode { get; set; }
    public required string ServiceCode { get; set; }

    /// <summary>이번 단계는 월 단위만 지원한다.</summary>
    public string BillingPeriod { get; set; } = "Monthly";

    public decimal IncludedQuantity { get; set; }
    public decimal? HardLimitQuantity { get; set; }
    public bool OverageAllowed { get; set; }
    public decimal OfflineEmergencyAllowance { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
