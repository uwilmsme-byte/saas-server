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

    /// <summary>기본 20분(2단계 기준값). 1단계 문서의 5분 예시보다 완화됨 — appsettings로 조정 가능.</summary>
    public int HeartbeatIntervalSeconds { get; set; } = 1200;
    public int EntitlementRefreshIntervalSeconds { get; set; } = 86400;
    public int GracePeriodDays { get; set; } = 30;

    /// <summary>중앙 API 접속 실패 시 backoff 기준값(초). 실제 대기시간은 지수적으로 증가한다.</summary>
    public int BackoffBaseSeconds { get; set; } = 10;
    public int BackoffMaxSeconds { get; set; } = 900;

    // --- 2단계: 사용량 계량 ---

    /// <summary>내구성 있는 로컬 usage 큐(SQLite) 파일 경로.</summary>
    public string UsageQueueDbPath { get; set; } = "/var/lib/hubone-agent/usage-queue.db";

    /// <summary>마지막으로 받은 usage policy(포함량/한도) 캐시 파일. entitlement 캐시와 달리 서명하지 않는다 —
    /// 위변조되어도 피해 범위가 작은 offline emergency allowance 판단에만 쓰이고, 온라인 시 항상 중앙이 재검증한다.</summary>
    public string UsagePolicyCacheFilePath { get; set; } = "/var/lib/hubone-agent/usage-policy-cache.json";

    /// <summary>큐 동기화 시도 주기(초). heartbeat보다 짧게 잡아 큐가 오래 쌓이지 않게 한다.</summary>
    public int UsageQueueSyncIntervalSeconds { get; set; } = 60;

    /// <summary>한 번 동기화 시도에서 전송할 최대 이벤트 수.</summary>
    public int UsageQueueBatchSize { get; set; } = 50;

    /// <summary>Acknowledged/PermanentlyRejected/Cancelled 상태로 이 일수보다 오래된 행은 정리한다.</summary>
    public int UsageQueueRetentionDays { get; set; } = 14;

    /// <summary>미전송(Queued/RetryScheduled) 행이 이 개수를 넘으면 경고 로그를 남기고 신규 사용량 기록을 거부한다
    /// (core.local_operations 등 로컬 핵심 기능에는 영향 없음 — 사용량 기록만 보수적으로 멈춘다).</summary>
    public int UsageQueueMaxPendingItems { get; set; } = 20_000;

    /// <summary>로컬 usage HTTP 리스너를 localhost에만 바인딩한다 — 외부 노출 금지.</summary>
    public string LocalHttpListenAddress { get; set; } = "127.0.0.1";
    public int LocalHttpPort { get; set; } = 7089;

    /// <summary>로컬에서 발급한 UsageAuthorization의 유효기간(분).</summary>
    public int LocalUsageAuthorizationTtlMinutes { get; set; } = 10;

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

    // --- 3단계: 안전한 원격 업데이트 (Local Agent ↔ Updater 인계) ---

    /// <summary>update-plan 조회 주기(초). Updater가 timely하게 반응할 수 있도록 heartbeat보다 짧게 잡는다.</summary>
    public int UpdatePlanPollIntervalSeconds { get; set; } = 900;

    /// <summary>Local Agent가 최신 update plan을 기록하는 공유 파일 — hubone-updater.service가 이 파일을 읽는다.</summary>
    public string UpdatePlanHandoffFilePath { get; set; } = "/opt/hubone/shared/update-plan.json";

    /// <summary>Updater가 진행 상태를 기록하는 공유 파일 — Local Agent가 관찰해 중앙에 전달한다.</summary>
    public string UpdateProgressHandoffFilePath { get; set; } = "/opt/hubone/shared/update-progress.json";

    // --- 4단계: 병원 승인형 원격 진단/안전한 원격 지원 ---

    /// <summary>진단/원격조치 대기 요청을 저장하는 SQLite 파일. 재시작 후에도 승인 대기 상태가 유지된다.</summary>
    public string SupportRequestDbPath { get; set; } = "/var/lib/hubone-agent/support-requests.db";

    /// <summary>중앙에 새 지원 요청이 있는지 확인하는 주기(초).</summary>
    public int SupportPollIntervalSeconds { get; set; } = 300;

    /// <summary>진단 번들을 만드는 동안 사용할 임시 디렉터리. 업로드 성공 직후 항상 삭제한다.</summary>
    public string DiagnosticTempDirectory { get; set; } = "/var/lib/hubone-agent/diagnostic-tmp";

    /// <summary>HUBONE 애플리케이션 로그 파일 경로(hubone.application_log collector가 읽는다).</summary>
    public string? HuboneApplicationLogFilePath { get; set; }

    /// <summary>Local Agent 자신의 로그 파일 경로(hubone.local_agent_log collector).</summary>
    public string? LocalAgentLogFilePath { get; set; }

    /// <summary>Asterisk 로그 파일 경로(pbx.asterisk_error_log collector) — 통화 상세/전화번호는 여기서도 마스킹된다.</summary>
    public string? AsteriskLogFilePath { get; set; }

    /// <summary>Hubone.Updater 시도 로그 파일 경로(updater.attempt_log collector).</summary>
    public string? UpdaterAttemptLogFilePath { get; set; }

    /// <summary>수집원 텍스트 파일에서 읽어올 최대 줄 수(collector 공통 상한, RedactionPolicy.MaxLines와 별개).</summary>
    public int DiagnosticCollectorMaxLines { get; set; } = 2000;

    /// <summary>hubone-agent 자신을 재시작할 때 사용할 systemd unit 이름(hubone.local_agent_restart action).</summary>
    public string LocalAgentServiceUnitName { get; set; } = "hubone-agent.service";

    /// <summary>hubone.updater.retry_health_check action이 재시작시킬 unit 이름.</summary>
    public string UpdaterServiceUnitName { get; set; } = "hubone-updater.service";
}
