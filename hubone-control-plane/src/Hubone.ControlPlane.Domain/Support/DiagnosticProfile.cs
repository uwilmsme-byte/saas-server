namespace Hubone.ControlPlane.Domain.Support;

/// <summary>
/// 사전 정의된 진단 수집 프로필. "폴더 전체"나 "전체 journal"을 수집하는 요청은 만들 수 없다 —
/// 항상 이 카탈로그(allowlist)에 있는 profile 하나를 지정해야 한다. UsageServiceCatalog처럼
/// DB 기반이라 배포 없이 새 프로필을 추가할 수 있다.
/// </summary>
public class DiagnosticProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string ProfileCode { get; set; }
    public required string DisplayName { get; set; }
    public string? Description { get; set; }

    public int DefaultRetentionDays { get; set; } = 7;

    /// <summary>요구사항상 모든 profile이 30일을 넘지 않아야 한다 — 컬럼 자체로도 문서화.</summary>
    public int MaxRetentionDays { get; set; } = 30;

    public long MaxBundleSizeBytes { get; set; } = 50 * 1024 * 1024; // 50MB 기본값

    /// <summary>이번 단계는 항상 true — 병원 승인 없이 자동 업로드하는 경로는 아직 없다.</summary>
    public bool RequiresClinicApproval { get; set; } = true;

    /// <summary>이 profile이 실제로 수집하는 collector 식별자 목록(JSON 배열). Local Agent가 그대로 매핑에 사용.</summary>
    public required string AllowedCollectorsJson { get; set; }

    public string RedactionPolicyVersion { get; set; } = "1.0";
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
