namespace Hubone.ControlPlane.Infrastructure.Options;

/// <summary>
/// appsettings/환경변수의 "ControlPlane" 섹션에 바인딩되는 운영 설정.
/// 비밀값(SigningKeySeedBase64, AdminApiKey)은 반드시 환경변수/시크릿으로 주입하고
/// repository에는 development 기본값 외에 커밋하지 않는다.
/// </summary>
public sealed class ControlPlaneOptions
{
    public const string SectionName = "ControlPlane";

    /// <summary>Local Agent heartbeat 권장 주기(초). 기본 20분.</summary>
    public int HeartbeatIntervalSeconds { get; set; } = 1200;

    /// <summary>Local Agent entitlement 갱신 권장 주기(초). 기본 24시간.</summary>
    public int EntitlementRefreshIntervalSeconds { get; set; } = 86400;

    /// <summary>구독/entitlement 만료 후에도 구독형 기능을 유지하는 grace 기간(일). 기본 30일.</summary>
    public int GracePeriodDays { get; set; } = 30;

    /// <summary>발급되는 enrollment token의 유효기간(분). 기본 60분.</summary>
    public int EnrollmentTokenTtlMinutes { get; set; } = 60;

    /// <summary>
    /// 구독에 명시적 종료일이 없을 때(예: 평가판 없는 무기한 active) entitlement payload에
    /// 부여하는 기본 유효기간(일). Local Agent가 최소 이 주기로 재발급을 받도록 강제해
    /// 중앙에서의 revoke/plan 변경이 무한정 지연 반영되지 않게 한다.
    /// </summary>
    public int DefaultEntitlementTtlDays { get; set; } = 35;

    /// <summary>Ed25519 개인키 seed(32바이트, base64). 중앙 API에만 존재해야 한다.</summary>
    public string SigningKeySeedBase64 { get; set; } = string.Empty;

    /// <summary>초기 MVP 운영자 API 인증용 API key. 향후 OAuth/관리자 계정으로 교체 예정.</summary>
    public string AdminApiKey { get; set; } = string.Empty;

    // --- 2단계: 사용량 계량 ---

    /// <summary>온라인 UsageAuthorization의 유효기간(분). 이 시간 안에 complete/cancel이 와야 한다.</summary>
    public int UsageAuthorizationTtlMinutes { get; set; } = 10;

    /// <summary>이 시간(시) 동안 Local Agent의 usage 큐 동기화 성공이 없으면 QueueSyncStale 알림을 낸다.</summary>
    public int UsageQueueSyncStaleHours { get; set; } = 24;

    // --- 3단계: 안전한 원격 업데이트 ---

    /// <summary>
    /// release manifest 서명용 Ed25519 개인키 seed(32바이트, base64). entitlement 서명 키와
    /// **반드시 분리**한다 — 두 키 중 하나가 유출돼도 다른 하나(임의 파일 배포 vs 임의 entitlement 위조)로
    /// 피해가 번지지 않게 하기 위함이다.
    /// </summary>
    public string UpdateSigningKeySeedBase64 { get; set; } = string.Empty;

    /// <summary>artifact presigned URL의 유효기간(분). 기본 15분 — 다운로드 실패 시 재조회하면 새 URL을 받는다.</summary>
    public int UpdateArtifactUrlTtlMinutes { get; set; } = 15;

    /// <summary>
    /// 로컬 파일시스템 기반 artifact storage 루트 디렉터리. 운영에서는 실제 object storage(S3/Blob)로
    /// 교체할 수 있도록 IArtifactStorage 인터페이스 뒤에 숨겨져 있다.
    /// </summary>
    public string ArtifactStorageRootPath { get; set; } = "/var/lib/hubone-control-plane/artifacts";

    // --- 4단계: 병원 승인형 원격 진단/안전한 원격 지원 ---

    /// <summary>진단/원격조치 요청의 기본 만료(시간). 기본 72시간.</summary>
    public int SupportRequestExpiryHours { get; set; } = 72;

    /// <summary>진단 번들 업로드 presigned URL의 유효기간(분). 기본 30분(대용량 업로드 고려, 다운로드보다 여유 있게).</summary>
    public int DiagnosticUploadUrlTtlMinutes { get; set; } = 30;

    /// <summary>진단 번들 다운로드 presigned URL의 유효기간(분). 기본 15분.</summary>
    public int DiagnosticDownloadUrlTtlMinutes { get; set; } = 15;

    /// <summary>보존기간이 지난 번들을 정리하는 백그라운드 작업 주기(분). 기본 60분.</summary>
    public int BundleCleanupIntervalMinutes { get; set; } = 60;

    /// <summary>승인 대기 상태가 이 시간(시)을 넘으면 ClinicApprovalPending24h 알림을 낸다.</summary>
    public int SupportApprovalPendingAlertHours { get; set; } = 24;

    // --- 5단계: 구독·과금·청구 ---

    /// <summary>RateCardItem에 VatRate가 없을 때 쓰는 기본 부가세율(10%).</summary>
    public decimal DefaultVatRate { get; set; } = 0.10m;

    /// <summary>BillingWorker 실행 주기(시간). 월 1회 이벤트지만 anchor day를 그날 안에 놓치지 않도록 촘촘히 돈다.</summary>
    public int BillingWorkerIntervalHours { get; set; } = 6;

    /// <summary>grace 종료 며칠 전부터 ContractGracePeriodEnding 알림을 낼지.</summary>
    public int BillingGraceAlertLeadDays { get; set; } = 3;
}
