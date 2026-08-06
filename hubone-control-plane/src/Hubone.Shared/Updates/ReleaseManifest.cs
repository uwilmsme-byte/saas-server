namespace Hubone.Shared.Updates;

/// <summary>
/// 서명 대상이 되는 릴리스 manifest. Api(발행 시)와 Updater(검증 시)가 동일한 타입/직렬화
/// 규약을 공유해야 서명이 성립한다 — Entitlement의 EntitlementPayload/EntitlementJson과 같은 패턴.
/// </summary>
public sealed class ReleaseManifest
{
    public string Product { get; set; } = "HuboneServer";
    public required string Version { get; set; }

    /// <summary>"Beta" | "Stable".</summary>
    public required string Channel { get; set; }

    public DateTime PublishedAtUtc { get; set; }
    public required string ArtifactSha256 { get; set; }
    public long ArtifactSizeBytes { get; set; }

    public string? MinimumSupportedVersion { get; set; }
    public int MinimumDatabaseSchemaVersion { get; set; }
    public int MaximumDatabaseSchemaVersion { get; set; }

    /// <summary>false면 이 release는 자동 rollback 대상에서 제외되고 배포 자체가 더 신중하게 취급돼야 한다.</summary>
    public bool RollbackCompatible { get; set; } = true;

    public ManifestHealthCheck HealthCheck { get; set; } = new();
}

public sealed class ManifestHealthCheck
{
    public int TimeoutSeconds { get; set; } = 180;
    public List<string> RequiredEndpoints { get; set; } = new() { "/healthz", "/readyz" };
}

public sealed class SignedReleaseManifest
{
    public required ReleaseManifest Manifest { get; set; }
    public required string SignatureBase64 { get; set; }
}
