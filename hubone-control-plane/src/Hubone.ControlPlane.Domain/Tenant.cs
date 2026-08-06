namespace Hubone.ControlPlane.Domain;

/// <summary>병원 단위 고객.</summary>
public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public TenantStatus Status { get; set; } = TenantStatus.Active;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public List<Site> Sites { get; set; } = new();
    public List<Device> Devices { get; set; } = new();
    public List<Subscription> Subscriptions { get; set; } = new();
    public List<FeatureEntitlement> FeatureEntitlements { get; set; } = new();
}
