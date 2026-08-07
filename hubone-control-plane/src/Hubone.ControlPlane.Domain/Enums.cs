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

/// <summary>공개 가입 신청 페이지에서 들어온 요청의 검토 상태. Approved가 되기 전에는 Tenant가 만들어지지 않는다.</summary>
public enum TenantSignupStatus
{
    Pending,
    Approved,
    Rejected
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

/// <summary>
/// 진단 요청/원격 조치 요청이 공유하는 승인 흐름 상태. 병원 승인(AwaitingClinicApproval→Approved/Rejected)
/// 없이는 Collecting/Executing으로 넘어가지 않는다 — 이 순서 자체가 4단계의 핵심 안전장치다.
/// </summary>
public enum DiagnosticRequestStatus
{
    Requested,
    DeliveredToDevice,
    AwaitingClinicApproval,
    Approved,
    Rejected,
    Collecting,
    Uploading,
    Completed,
    Expired,
    Failed,
    Cancelled
}

public enum DiagnosticBundleStatus
{
    Available,
    Deleted,
    Expired,
    Corrupted
}

public enum DiagnosticAccessAction
{
    Listed,
    DownloadUrlIssued,
    Downloaded,
    Deleted
}

public enum RemoteActionStatus
{
    Requested,
    DeliveredToDevice,
    AwaitingClinicApproval,
    Approved,
    Rejected,
    Executing,
    Completed,
    Failed,
    Cancelled,
    Expired
}

/// <summary>
/// 허용된 원격 조치 전체 목록. 이 enum에 없는 문자열은 애초에 RemoteActionRequest를 만들 수 없다 —
/// 문자열을 shell command로 바로 실행하는 경로 자체가 존재하지 않는다.
/// </summary>
public enum RemoteActionCode
{
    ServiceStatusRefresh,
    HuboneServiceRestart,
    HuboneLocalAgentRestart,
    HuboneUpdaterRetryHealthCheck,
    UpdatePlanCheck
}

public enum SupportAlertType
{
    ClinicApprovalPending24h,
    RequestExpired,
    CollectionOrUploadFailed,
    ChecksumVerificationFailed,
    RetentionDeletionFailed,
    RemoteActionExecutionFailed,
    RemoteActionRepeatedFailure,
    BundleSizeExceeded,
    RedactionViolationDetected,
}

public enum SupportAlertSeverity
{
    Info,
    Warning,
    Critical
}

// ===== 5단계: 구독·과금·청구 =====

public enum ProductType
{
    OneTime,
    Recurring,
    Metered
}

public enum BillingUnit
{
    Month,
    Year,
    Each,
    Seconds,
    Tokens,
    Messages
}

public enum ContractStatus
{
    Draft,
    Active,
    Suspended,
    Ended,
    Cancelled
}

public enum BillingCycle
{
    Monthly,
    Quarterly,
    Yearly
}

public enum ContractLineBillingType
{
    OneTime,
    Recurring,
    Metered
}

public enum DiscountType
{
    None,
    FixedAmount,
    Percentage
}

public enum BillingPeriodStatus
{
    Open,
    Calculating,
    Draft,
    Finalized,
    Voided
}

public enum InvoiceStatus
{
    Draft,
    ReadyForReview,
    Issued,
    PartiallyPaid,
    Paid,
    Overdue,
    Voided,
    WrittenOff
}

public enum InvoiceLineType
{
    Subscription,
    Usage,
    OneTime,
    Discount,
    Credit,
    ManualAdjustment
}

public enum PaymentMethod
{
    BankTransfer,
    CardManual,
    Cash,
    Other
}

public enum BillingAdjustmentType
{
    Credit,
    Debit,
    Waiver,
    RefundPending
}

/// <summary>운영자가 실행해야 실제 반영되는 알림 전용 타입 — 이 enum이 발생해도 entitlement는 자동으로 바뀌지 않는다.</summary>
public enum BillingAlertType
{
    ContractGracePeriodEnding,
    ContractGracePeriodEnded,
    InvoiceOverdue,
    InvoiceIssueBlockedDuplicatePeriod
}

public enum BillingAlertSeverity
{
    Info,
    Warning,
    Critical
}
