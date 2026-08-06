namespace Hubone.Shared.Support;

/// <summary>
/// 진단 번들 안에 담기는 bundle-manifest.json의 구조. 수집 대상/제외 대상/마스킹 집계만 담고
/// 원본 값(환자정보, 시크릿 등)은 어디에도 포함하지 않는다 — 이 매니페스트 자체가 감사 증적이다.
/// </summary>
public sealed class BundleManifest
{
    public required string ProfileCode { get; set; }
    public required string RedactionPolicyVersion { get; set; }
    public DateTime CollectedAtUtc { get; set; } = DateTime.UtcNow;

    public List<BundleManifestItem> CollectedItems { get; set; } = new();
    public List<BundleManifestExcludedItem> ExcludedItems { get; set; } = new();
    public List<RedactionMatch> RedactionSummary { get; set; } = new();
}

/// <summary>실제로 번들에 포함된 항목 하나.</summary>
public sealed class BundleManifestItem
{
    /// <summary>수집원 안에서의 상대 경로/식별자 — 로컬 절대 경로 원문은 남기지 않는다.</summary>
    public required string SourceLabel { get; set; }

    public long OriginalSizeBytes { get; set; }
    public long RedactedSizeBytes { get; set; }
    public int RedactionMatchCount { get; set; }
    public bool Truncated { get; set; }
}

/// <summary>allowlist 밖이거나 처리에 실패해 번들에서 제외된 항목. 이유는 안전한 코드로만 남긴다.</summary>
public sealed class BundleManifestExcludedItem
{
    public required string SourceLabel { get; set; }

    /// <summary>"NotInAllowlist" | "SizeExceeded" | "RedactionFailed" | "ReadError" 등 안전한 사유 코드.</summary>
    public required string ReasonCode { get; set; }
}
