namespace Hubone.ControlPlane.Domain.Support;

/// <summary>다운로드 URL "발급"과 실제 "다운로드 시도"를 구분해서 남긴다.</summary>
public class DiagnosticBundleAccessLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DiagnosticBundleId { get; set; }

    /// <summary>Admin(운영자가 직접) 또는 System(예: presigned URL을 통한 실제 다운로드 시도, 삭제 스케줄러).</summary>
    public ActorType ActorType { get; set; }
    public required string ActorId { get; set; }

    public DiagnosticAccessAction Action { get; set; }

    /// <summary>원문 IP가 아니라 해시만 남긴다 — 그 자체가 개인정보가 될 수 있어서.</summary>
    public string? IpAddressHash { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
