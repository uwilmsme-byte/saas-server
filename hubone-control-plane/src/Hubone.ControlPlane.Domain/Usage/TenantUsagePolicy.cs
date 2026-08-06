namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>계약/병원별 UsagePlanAllowance override. 값이 null이면 plan 기본값을 그대로 쓴다.</summary>
public class TenantUsagePolicy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public required string ServiceCode { get; set; }

    public decimal? IncludedQuantityOverride { get; set; }
    public decimal? HardLimitQuantityOverride { get; set; }
    public bool? OverageAllowedOverride { get; set; }
    public decimal? OfflineEmergencyAllowanceOverride { get; set; }

    /// <summary>쉼표로 구분된 알림 임계치(%). 예: "50,80,100".</summary>
    public string AlertThresholdPercentsCsv { get; set; } = "50,80,100";

    public bool IsEnabled { get; set; } = true;
    public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveToUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public int[] GetAlertThresholdPercents()
        => AlertThresholdPercentsCsv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(int.Parse)
            .ToArray();
}
