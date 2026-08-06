namespace Hubone.ControlPlane.Domain;

public enum TenantStatus
{
    Active,
    Suspended,
    Cancelled
}

public enum SiteStatus
{
    Active,
    Suspended,
    Cancelled
}

public enum DeviceType
{
    Server,
    WindowsClient
}

public enum EnrollmentStatus
{
    Pending,
    Active,
    Revoked
}

public enum SubscriptionStatus
{
    Active,
    Grace,
    Expired,
    Suspended
}

public enum EntitlementSource
{
    Plan,
    ManualOverride,
    Beta
}

public enum HealthStatus
{
    Healthy,
    Warning,
    Critical
}

public enum ActorType
{
    System,
    Admin,
    Device
}

public enum UsageEventStatus
{
    Pending,
    Accepted,
    Rejected,
    Cancelled
}

public enum UsageEventSource
{
    LocalAgent,
    ServerIntegration,
    ManualAdjustment
}

public enum UsageSummaryStatus
{
    Normal,
    Warning,
    LimitReached,
    Blocked
}

public enum RateCardStatus
{
    Draft,
    Active,
    Retired
}

public enum UsageAlertType
{
    ThresholdReached,
    HardLimitReached,
    OfflineAllowanceThresholdReached,
    OfflineAllowanceExceeded,
    UsageSpike,
    QueueSyncStale,
}

public enum UsageAlertSeverity
{
    Info,
    Warning,
    Critical
}

public enum ReleaseChannel
{
    Beta,
    Stable
}

public enum ReleaseStatus
{
    Draft,
    Published,
    Withdrawn
}

public enum DeploymentTargetType
{
    Device,
    UpdateRing,
    Tenant
}

public enum DeploymentMode
{
    Manual,
    Scheduled,
    Auto
}

public enum DeploymentStatus
{
    Pending,
    Active,
    Paused,
    Cancelled,
    Completed
}

/// <summary>
/// Updater 상태 머신의 모든 단계. 순서대로 진행되며 실패 시 RollingBack/RolledBack/Failed로 빠진다.
/// update-state.json에도 이 값이 그대로 문자열로 저장되어, 재부팅 후 복구 시 마지막 단계를 판단하는 기준이 된다.
/// </summary>
public enum UpdateAttemptStatus
{
    Pending,
    Downloading,
    Downloaded,
    WaitingForWindow,
    WaitingForNoActiveCalls,
    PreflightFailed,
    Stopping,
    Switching,
    Starting,
    HealthChecking,
    Succeeded,
    RollingBack,
    RolledBack,
    Failed,
    Cancelled
}

/// <summary>운영자가 특정 Device에 낸 즉시 명령. Device가 다음 polling 때 가져간다(중앙이 직접 접속하지 않음).</summary>
public enum DeviceUpdateCommandType
{
    CheckNow,
    InstallNow
}

public enum DeviceUpdateCommandStatus
{
    Pending,
    Delivered,
    Completed,
    Failed
}

public enum UpdateAlertType
{
    PreflightFailed,
    BackupFailed,
    DeferredTooLong,
    AutoRollback,
    RollbackFailed,
    RepeatedFailure,
    StagingDiskLow,
    WithdrawnReleaseStillInstalled,
}

public enum UpdateAlertSeverity
{
    Info,
    Warning,
    Critical
}
