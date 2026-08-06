namespace Hubone.ControlPlane.Domain.Updates;

/// <summary>특정 release를 특정 대상(Device/UpdateRing/Tenant)에 배포하는 작업 단위.</summary>
public class Deployment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReleaseId { get; set; }

    public DeploymentTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }

    public required string RequestedBy { get; set; }
    public DeploymentMode Mode { get; set; } = DeploymentMode.Manual;

    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ScheduledAtUtc { get; set; }

    public DeploymentStatus Status { get; set; } = DeploymentStatus.Pending;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public SoftwareRelease? Release { get; set; }
}
