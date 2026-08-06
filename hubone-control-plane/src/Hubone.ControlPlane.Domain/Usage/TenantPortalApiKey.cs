namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>
/// 병원 포털(향후 HUBONE 설정 화면/고객 포털)이 자신의 Tenant 데이터만 읽을 수 있게 하는
/// 최소 인증 수단. 운영자 API가 발급하며, 원문은 저장하지 않고 해시만 저장한다(1단계 device
/// credential/enrollment token과 동일한 패턴).
/// </summary>
public class TenantPortalApiKey
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public required string KeyHash { get; set; }
    public bool IsRevoked { get; set; }
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAtUtc { get; set; }
}
