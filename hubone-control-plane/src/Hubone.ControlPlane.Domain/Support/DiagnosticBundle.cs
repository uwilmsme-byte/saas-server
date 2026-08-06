namespace Hubone.ControlPlane.Domain.Support;

/// <summary>
/// 업로드된 진단 번들. redaction이 끝난 결과만 담겨 있다는 전제 — 원문은 Local Agent 밖으로 나가지 않는다.
/// </summary>
public class DiagnosticBundle
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DiagnosticRequestId { get; set; }
    public Guid TenantId { get; set; }
    public Guid DeviceId { get; set; }
    public required string ProfileCode { get; set; }

    /// <summary>private object storage의 저장 key. IArtifactStorage(3단계와 공유)의 storageKey와 같은 개념.</summary>
    public required string StorageObjectKey { get; set; }
    public required string Sha256 { get; set; }
    public long SizeBytes { get; set; }

    /// <summary>"TlsAndServerSideEncryption" | "Aes256Bundle" 등 — 이번 단계 기본값은 전자(README 참고).</summary>
    public string EncryptionMode { get; set; } = "TlsAndServerSideEncryption";

    public required string RedactionPolicyVersion { get; set; }

    /// <summary>마스킹 종류별 횟수 등 집계만 — 원래 값은 절대 담지 않는다.</summary>
    public string? RedactionSummaryJson { get; set; }

    /// <summary>수집/제외 파일 목록과 제외 사유(bundle-manifest.json 원문).</summary>
    public required string BundleManifestJson { get; set; }

    public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime RetentionUntilUtc { get; set; }

    public DiagnosticBundleStatus Status { get; set; } = DiagnosticBundleStatus.Available;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
