namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>
/// 사용량 서비스 정의는 enum이 아니라 DB 기반 Catalog로 관리한다 — 새 서비스가 코드 배포 없이 추가될 수 있다.
/// </summary>
public class UsageServiceCatalog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string ServiceCode { get; set; }
    public required string DisplayName { get; set; }
    public required string Unit { get; set; }
    public bool IsMetered { get; set; } = true;
    public bool DefaultEnabled { get; set; } = true;

    /// <summary>
    /// false면 이 서비스는 중앙 접속이 끊긴 동안 절대 승인되지 않는다("중앙이 대신 결제/중계"하는
    /// 서비스에 사용). true면 OfflineEmergencyAllowance 한도 내에서 오프라인 승인이 가능하다.
    /// </summary>
    public bool SupportsOfflineAllowance { get; set; }

    /// <summary>이 서비스 사용을 위해 활성이어야 하는 FeatureCode (entitlement). null이면 별도 게이팅 없음.</summary>
    public string? RequiredFeatureCode { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
