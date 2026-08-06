namespace Hubone.ControlPlane.Domain;

/// <summary>병원(Tenant)별 기능 권한. Plan 유래 또는 운영자 수동 조정/베타 부여를 표현한다.</summary>
public class FeatureEntitlement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public required string FeatureCode { get; set; }
    public bool IsEnabled { get; set; }
    public EntitlementSource Source { get; set; } = EntitlementSource.Plan;
    public DateTime? StartsAtUtc { get; set; }
    public DateTime? EndsAtUtc { get; set; }
    public string? MetadataJson { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public Tenant? Tenant { get; set; }
}

// FeatureCode 상수 목록은 Hubone.Shared.FeatureCodes 참고 (Api/LocalAgent 공용,
// Domain은 Shared를 참조하므로 여기서 재정의하지 않는다).
