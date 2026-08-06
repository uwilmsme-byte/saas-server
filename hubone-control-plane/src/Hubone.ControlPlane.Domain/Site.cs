namespace Hubone.ControlPlane.Domain;

/// <summary>한 Tenant(병원)가 가질 수 있는 여러 지점 중 하나.</summary>
public class Site
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public required string Name { get; set; }
    public string TimeZone { get; set; } = "Asia/Seoul";
    public SiteStatus Status { get; set; } = SiteStatus.Active;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Tenant? Tenant { get; set; }
    public List<Device> Devices { get; set; } = new();
    public List<EnrollmentToken> EnrollmentTokens { get; set; } = new();
}
