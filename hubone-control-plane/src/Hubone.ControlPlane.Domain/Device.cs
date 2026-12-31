namespace Hubone.ControlPlane.Domain;

/// <summary>HUBONE 현장 서버 또는(향후) Windows 클라이언트를 표현한다.</summary>
public class Device
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid SiteId { get; set; }

    public DeviceType DeviceType { get; set; }
    public required string DisplayName { get; set; }
    public string? Hostname { get; set; }
    public string? OsDescription { get; set; }
    public string? AgentVersion { get; set; }
    public string? CurrentAppVersion { get; set; }
    /// <summary>Windows HuboneChart version. CurrentAppVersion remains the Linux server version.</summary>
    public string? CurrentChartAppVersion { get; set; }

    public EnrollmentStatus EnrollmentStatus { get; set; } = EnrollmentStatus.Pending;

    /// <summary>
    /// device credential 원문의 해시(hex). 원문은 등록 시 1회만 반환되고 저장하지 않는다.
    /// 초기 MVP는 고엔트로피 랜덤 secret 기반이며, 향후 mTLS/device certificate로 교체할 수 있도록
    /// 이 필드는 "현재 활성 credential의 해시"라는 의미만 가지고 인증 방식 자체에 종속되지 않는다.
    /// </summary>
    public string? CredentialHash { get; set; }
    public DateTime? CredentialIssuedAtUtc { get; set; }

    public DateTime RegisteredAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastSeenAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public Tenant? Tenant { get; set; }
    public Site? Site { get; set; }
    public List<DeviceHeartbeat> Heartbeats { get; set; } = new();

    public bool IsUsable => EnrollmentStatus == EnrollmentStatus.Active;
}
