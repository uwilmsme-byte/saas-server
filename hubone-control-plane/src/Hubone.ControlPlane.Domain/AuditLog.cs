namespace Hubone.ControlPlane.Domain;

/// <summary>권한/장비 등록/관리자 변경 등 보안에 중요한 이벤트 기록. 삭제/수정하지 않는다(append-only).</summary>
public class AuditLog
{
    public long Id { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? DeviceId { get; set; }
    public ActorType ActorType { get; set; }
    public required string ActorId { get; set; }
    public required string Action { get; set; }
    public required string TargetType { get; set; }
    public required string TargetId { get; set; }
    public string? MetadataJson { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Action 문자열 상수 — 자유 문자열 오타 방지용.</summary>
public static class AuditActions
{
    public const string TenantCreated = "tenant.created";
    public const string SiteCreated = "site.created";
    public const string EnrollmentTokenIssued = "enrollment_token.issued";
    public const string DeviceEnrolled = "device.enrolled";
    public const string DeviceRevoked = "device.revoked";
    public const string EntitlementChanged = "entitlement.changed";
}
