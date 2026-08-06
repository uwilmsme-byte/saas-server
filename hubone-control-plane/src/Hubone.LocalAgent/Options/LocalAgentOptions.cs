namespace Hubone.LocalAgent.Options;

/// <summary>appsettings.json / EnvironmentFile의 "LocalAgent" 섹션에 바인딩되는 설정.</summary>
public sealed class LocalAgentOptions
{
    public const string SectionName = "LocalAgent";

    public required string ControlPlaneBaseUrl { get; set; }

    /// <summary>Control Plane API의 Ed25519 public key. 배포 시 out-of-band로 함께 배포되어야 한다(동적 조회 금지).</summary>
    public required string SigningPublicKeyBase64 { get; set; }

    /// <summary>등록(enroll)에 사용할 1회용 토큰이 담긴 파일 경로. 등록 성공 후 재사용되지 않는다.</summary>
    public string EnrollmentTokenFilePath { get; set; } = "/etc/hubone-agent/enrollment-token.txt";

    /// <summary>등록 후 발급된 device credential을 저장하는 파일 (OS 권한 제한 필요).</summary>
    public string CredentialFilePath { get; set; } = "/etc/hubone-agent/device-credential.json";

    /// <summary>서명 검증된 entitlement 캐시 파일.</summary>
    public string EntitlementCacheFilePath { get; set; } = "/var/lib/hubone-agent/entitlement-cache.json";

    /// <summary>다른 프로세스가 읽을 수 있는 로컬 상태 스냅샷 파일 (health 용도).</summary>
    public string StatusFilePath { get; set; } = "/var/lib/hubone-agent/status.json";

    public int HeartbeatIntervalSeconds { get; set; } = 300;
    public int EntitlementRefreshIntervalSeconds { get; set; } = 86400;
    public int GracePeriodDays { get; set; } = 30;

    /// <summary>중앙 API 접속 실패 시 backoff 기준값(초). 실제 대기시간은 지수적으로 증가한다.</summary>
    public int BackoffBaseSeconds { get; set; } = 10;
    public int BackoffMaxSeconds { get; set; } = 900;

    public string AgentVersion { get; set; } = "0.1.0";

    /// <summary>상태를 수집할 systemd unit 이름 목록. 하드코딩하지 않고 설정으로 관리한다.</summary>
    public List<string> ManagedServices { get; set; } = new()
    {
        "hubone.service",
        "hubone-status.service",
        "asterisk.service",
        "postgresql.service",
    };

    /// <summary>이 이름의 unit이 HUBONE 자체 서비스로 취급되어 heartbeat의 HuboneServiceStatus에 매핑된다.</summary>
    public string HuboneServiceUnitName { get; set; } = "hubone.service";

    /// <summary>PBX(Asterisk) 서비스로 취급되어 heartbeat의 PbxServiceStatus에 매핑된다.</summary>
    public string PbxServiceUnitName { get; set; } = "asterisk.service";

    /// <summary>DB 서비스로 취급되어 heartbeat의 DatabaseServiceStatus에 매핑된다.</summary>
    public string DatabaseServiceUnitName { get; set; } = "postgresql.service";

    /// <summary>디스크 여유공간을 측정할 경로.</summary>
    public string DiskPathToMonitor { get; set; } = "/";
}
