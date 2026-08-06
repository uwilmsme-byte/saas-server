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
