using System.Security.Cryptography;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Updates;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

public sealed class ReleaseService : IReleaseService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IArtifactStorage _artifactStorage;
    private readonly UpdateManifestSigner _signer;
    private readonly IAuditLogService _auditLog;

    public ReleaseService(ControlPlaneDbContext db, IArtifactStorage artifactStorage, UpdateManifestSigner signer, IAuditLogService auditLog)
    {
        _db = db;
        _artifactStorage = artifactStorage;
        _signer = signer;
        _auditLog = auditLog;
    }

    public async Task<SoftwareRelease> CreateDraftAsync(CreateReleaseRequest request, Stream artifactContent, CancellationToken ct = default)
    {
        var exists = await _db.SoftwareReleases.AnyAsync(r => r.Product == request.Product && r.Version == request.Version, ct);
        if (exists)
        {
            throw new ReleaseVersionAlreadyExistsException(request.Product, request.Version);
        }

        string storageKey;
        try
        {
            storageKey = await _artifactStorage.SaveAsync(request.Product, request.Version, artifactContent, ct);
        }
        catch (ArtifactAlreadyExistsException)
        {
            throw new ReleaseVersionAlreadyExistsException(request.Product, request.Version);
        }

        // 서버가 직접 계산한다 — 업로더가 주장하는 해시를 신뢰하지 않는다.
        using (var readBack = _artifactStorage.OpenRead(storageKey))
        {
            var sha256 = Convert.ToHexString(await SHA256.HashDataAsync(readBack, ct)).ToLowerInvariant();
            var size = _artifactStorage.GetLength(storageKey);

            var release = new SoftwareRelease
            {
                Product = request.Product,
                Version = request.Version,
                Channel = request.Channel,
                Status = ReleaseStatus.Draft,
                ReleaseNotes = request.ReleaseNotes,
                ArtifactUrl = storageKey,
                ArtifactSha256 = sha256,
                ArtifactSizeBytes = size,
                ManifestJson = string.Empty, // Publish 시점에 채워짐
                SignatureBase64 = string.Empty,
                MinimumSupportedVersion = request.MinimumSupportedVersion,
                IsRollbackCompatible = request.RollbackCompatible,
                MinimumDatabaseSchemaVersion = request.MinimumDatabaseSchemaVersion,
                MaximumDatabaseSchemaVersion = request.MaximumDatabaseSchemaVersion > 0
                    ? request.MaximumDatabaseSchemaVersion : request.MinimumDatabaseSchemaVersion,
                HealthCheckTimeoutSeconds = request.HealthCheckTimeoutSeconds > 0 ? request.HealthCheckTimeoutSeconds : 180,
                HealthCheckRequiredEndpointsCsv = request.HealthCheckRequiredEndpoints is { Count: > 0 }
                    ? string.Join(',', request.HealthCheckRequiredEndpoints) : "/healthz,/readyz",
            };

            _db.SoftwareReleases.Add(release);
            await _db.SaveChangesAsync(ct);

            await _auditLog.LogAsync(ActorType.Admin, request.RequestedBy, AuditActions.ReleaseCreated, "SoftwareRelease", release.Id.ToString(), ct: ct);

            return release;
        }
    }

    public async Task<SoftwareRelease> PublishAsync(Guid releaseId, string actorId, CancellationToken ct = default)
    {
        var release = await _db.SoftwareReleases.FirstOrDefaultAsync(r => r.Id == releaseId, ct)
            ?? throw new ReleaseNotFoundException(releaseId);

        if (release.Status != ReleaseStatus.Draft)
        {
            throw new ReleaseInvalidStateException($"Release {releaseId} is {release.Status}, only Draft releases can be published.");
        }

        // HuboneChart manifests and ECDSA signatures are publisher-owned opaque bytes.
        // Publish changes lifecycle state only; it never reconstructs or signs the manifest.
        if (string.Equals(release.Product, ChartAppReleaseService.Product, StringComparison.OrdinalIgnoreCase))
        {
            if (release.OriginalManifestBytes is null || release.OriginalSignatureBytes is null)
                throw new ReleaseInvalidStateException("HuboneChart release is missing its original manifest or signature bytes.");
            using var chartArtifact = _artifactStorage.OpenRead(release.ArtifactUrl);
            var chartHash = Convert.ToHexString(await SHA256.HashDataAsync(chartArtifact, ct)).ToLowerInvariant();
            if (_artifactStorage.GetLength(release.ArtifactUrl) != release.ArtifactSizeBytes || chartHash != release.ArtifactSha256)
                throw new ReleaseArtifactVerificationFailedException("Chart artifact changed after upload.");
            release.Status = ReleaseStatus.Published;
            release.PublishedAtUtc = DateTime.UtcNow;
            release.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.ReleasePublished, "SoftwareRelease", release.Id.ToString(), ct: ct);
            return release;
        }

        // artifact 재검증 — draft 생성 이후 storage에서 손상/변조되지 않았는지 다시 확인한다.
        using (var readBack = _artifactStorage.OpenRead(release.ArtifactUrl))
        {
            var sha256 = Convert.ToHexString(await SHA256.HashDataAsync(readBack, ct)).ToLowerInvariant();
            if (!string.Equals(sha256, release.ArtifactSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new ReleaseArtifactVerificationFailedException("SHA-256 mismatch on re-verification.");
            }
        }
        var actualSize = _artifactStorage.GetLength(release.ArtifactUrl);
        if (actualSize != release.ArtifactSizeBytes)
        {
            throw new ReleaseArtifactVerificationFailedException("Artifact size mismatch on re-verification.");
        }

        var now = DateTime.UtcNow;
        var manifest = new ReleaseManifest
        {
            Product = release.Product,
            Version = release.Version,
            Channel = release.Channel.ToString(),
            PublishedAtUtc = now,
            ArtifactSha256 = release.ArtifactSha256,
            ArtifactSizeBytes = release.ArtifactSizeBytes,
            MinimumSupportedVersion = release.MinimumSupportedVersion,
            MinimumDatabaseSchemaVersion = release.MinimumDatabaseSchemaVersion,
            MaximumDatabaseSchemaVersion = release.MaximumDatabaseSchemaVersion,
            RollbackCompatible = release.IsRollbackCompatible,
            HealthCheck = new ManifestHealthCheck
            {
                TimeoutSeconds = release.HealthCheckTimeoutSeconds,
                RequiredEndpoints = release.HealthCheckRequiredEndpointsCsv
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            },
        };

        var signatureBytes = _signer.Signer.Sign(ReleaseManifestJson.GetCanonicalBytes(manifest));

        release.ManifestJson = ReleaseManifestJson.Serialize(manifest);
        release.SignatureBase64 = Convert.ToBase64String(signatureBytes);
        release.Status = ReleaseStatus.Published;
        release.PublishedAtUtc = now;
        release.UpdatedAtUtc = now;

        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.ReleasePublished, "SoftwareRelease", release.Id.ToString(), ct: ct);

        return release;
    }

    public async Task<SoftwareRelease> WithdrawAsync(Guid releaseId, string actorId, CancellationToken ct = default)
    {
        var release = await _db.SoftwareReleases.FirstOrDefaultAsync(r => r.Id == releaseId, ct)
            ?? throw new ReleaseNotFoundException(releaseId);

        if (release.Status == ReleaseStatus.Withdrawn)
        {
            return release;
        }

        release.Status = ReleaseStatus.Withdrawn;
        release.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.ReleaseWithdrawn, "SoftwareRelease", release.Id.ToString(), ct: ct);

        return release;
    }
}
