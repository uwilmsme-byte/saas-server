namespace Hubone.ControlPlane.Domain;

/// <summary>
/// Site 단위로 발급되는 1회용 장비 등록 토큰.
/// 원문은 발급 시 운영자에게만 반환되고 DB에는 해시만 저장한다.
/// </summary>
public class EnrollmentToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid SiteId { get; set; }

    /// <summary>토큰 원문의 SHA-256 해시(hex). 원문은 저장하지 않는다.</summary>
    public required string TokenHash { get; set; }

    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? UsedAtUtc { get; set; }
    public Guid? UsedByDeviceId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool IsUsed => UsedAtUtc.HasValue;
    public bool IsExpired(DateTime nowUtc) => nowUtc >= ExpiresAtUtc;

    public Site? Site { get; set; }
}
