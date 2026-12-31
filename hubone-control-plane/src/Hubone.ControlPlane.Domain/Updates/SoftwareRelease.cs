namespace Hubone.ControlPlane.Domain.Updates;

/// <summary>
/// 서명된 배포 가능 버전 하나. Published 상태가 된 뒤에는 artifact/manifest를 수정하지 않는다 —
/// 문제가 생기면 새 release를 내거나 이 release를 Withdrawn으로 바꾼다(삭제하지 않음).
/// </summary>
public class SoftwareRelease
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>"HuboneServer" 등. enum으로 고정하지 않는다 — 향후 Windows Client 등으로 확장.</summary>
    public required string Product { get; set; }

    public required string Version { get; set; }
    public ReleaseChannel Channel { get; set; } = ReleaseChannel.Beta;
    public ReleaseStatus Status { get; set; } = ReleaseStatus.Draft;

    public string? ReleaseNotes { get; set; }

    /// <summary>Immutable object storage(또는 로컬 파일 스토리지)의 artifact 위치. presigned URL은 요청마다 별도 발급.</summary>
    public required string ArtifactUrl { get; set; }
    public required string ArtifactSha256 { get; set; }
    public long ArtifactSizeBytes { get; set; }

    /// <summary>서명 대상이 된 canonical manifest JSON 원문(검증 시 재구성 대신 그대로 재사용).</summary>
    public required string ManifestJson { get; set; }
    public required string SignatureBase64 { get; set; }

    /// <summary>HuboneChart publisher supplied manifest and DER signature, stored byte-for-byte.</summary>
    public byte[]? OriginalManifestBytes { get; set; }
    public byte[]? OriginalSignatureBytes { get; set; }
    public string? Commit { get; set; }
    public DateTime? MadeAtUtc { get; set; }
    public int ServerLevel { get; set; }

    /// <summary>이 버전보다 낮은 현재 설치 버전에는 이 release를 적용하지 않는다.</summary>
    public string? MinimumSupportedVersion { get; set; }

    public bool IsRollbackCompatible { get; set; } = true;

    /// <summary>이 release가 요구하는 로컬 DB(HUBONE 앱 자체 DB) schema 버전 범위 — manifest에도 그대로 실린다.</summary>
    public int MinimumDatabaseSchemaVersion { get; set; }
    public int MaximumDatabaseSchemaVersion { get; set; }

    public int HealthCheckTimeoutSeconds { get; set; } = 180;
    public string HealthCheckRequiredEndpointsCsv { get; set; } = "/healthz,/readyz";

    public DateTime? PublishedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
