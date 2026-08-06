using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

public sealed record CreateReleaseRequest(
    string Product,
    string Version,
    ReleaseChannel Channel,
    string? ReleaseNotes,
    string? MinimumSupportedVersion,
    int MinimumDatabaseSchemaVersion,
    int MaximumDatabaseSchemaVersion,
    bool RollbackCompatible,
    int HealthCheckTimeoutSeconds,
    List<string> HealthCheckRequiredEndpoints,
    string RequestedBy);

public interface IReleaseService
{
    /// <summary>
    /// artifact를 저장소에 저장하고 SHA-256/크기를 서버가 직접 계산해 Draft release를 만든다.
    /// private key는 여기서 쓰이지 않는다 — 서명은 Publish 시점에만 이뤄진다.
    /// </summary>
    Task<SoftwareRelease> CreateDraftAsync(CreateReleaseRequest request, Stream artifactContent, CancellationToken ct = default);

    /// <summary>artifact를 재검증한 뒤 manifest를 만들어 Ed25519로 서명하고 Published로 전환한다.</summary>
    Task<SoftwareRelease> PublishAsync(Guid releaseId, string actorId, CancellationToken ct = default);

    /// <summary>artifact/manifest는 그대로 두고 상태만 Withdrawn으로 바꾼다 — 삭제하지 않는다.</summary>
    Task<SoftwareRelease> WithdrawAsync(Guid releaseId, string actorId, CancellationToken ct = default);
}

public sealed class ReleaseVersionAlreadyExistsException : Exception
{
    public ReleaseVersionAlreadyExistsException(string product, string version)
        : base($"A release for {product} {version} already exists.")
    {
    }
}

public sealed class ReleaseNotFoundException : Exception
{
    public ReleaseNotFoundException(Guid releaseId) : base($"Release {releaseId} not found.")
    {
    }
}

public sealed class ReleaseArtifactVerificationFailedException : Exception
{
    public ReleaseArtifactVerificationFailedException(string reason) : base($"Artifact re-verification failed: {reason}")
    {
    }
}

public sealed class ReleaseInvalidStateException : Exception
{
    public ReleaseInvalidStateException(string message) : base(message)
    {
    }
}
