namespace Hubone.ControlPlane.Domain.Updates;

/// <summary>점진 배포 단계(예: Internal → Beta → Stable). DB 기반이라 운영자가 새 ring을 추가할 수 있다.</summary>
public class UpdateRing
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
