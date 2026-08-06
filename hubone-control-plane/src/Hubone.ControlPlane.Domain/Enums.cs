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
