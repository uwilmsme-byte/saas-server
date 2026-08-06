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
}
