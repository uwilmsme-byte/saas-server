using System.Security.Cryptography;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

public sealed class ChartAppReleaseService
{
    public const string Product = "HuboneChart";
    private readonly ControlPlaneDbContext _db;
    private readonly IArtifactStorage _storage;
    private readonly IAuditLogService _auditLog;

    public ChartAppReleaseService(ControlPlaneDbContext db, IArtifactStorage storage, IAuditLogService auditLog)
    {
        _db = db;
        _storage = storage;
        _auditLog = auditLog;
    }

    public async Task<SoftwareRelease> CreateAsync(byte[] manifestBytes, byte[] signatureBytes, Stream artifact, ReleaseChannel channel, string actorId, CancellationToken ct)
    {
        if (signatureBytes.Length == 0) throw new ChartAppManifestException("signature is empty.");
        using var json = JsonDocument.Parse(manifestBytes);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("product", out var product) || product.ValueKind != JsonValueKind.String || product.GetString() != Product ||
            !root.TryGetProperty("version", out var versionElement) || versionElement.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("size", out var sizeElement) || !sizeElement.TryGetInt64(out var expectedSize) ||
            !root.TryGetProperty("sha256", out var hashElement) || hashElement.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("commit", out var commit) || commit.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("made", out var made) || made.ValueKind != JsonValueKind.String ||
            !DateTimeOffset.TryParse(made.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var madeAt) ||
            !root.TryGetProperty("server_level", out var serverLevel) || !serverLevel.TryGetInt32(out var level) ||
            !root.TryGetProperty("notes", out var notes) || notes.ValueKind != JsonValueKind.String)
            throw new ChartAppManifestException("manifest is missing required fields or has invalid field types.");
        var version = versionElement.GetString();
        var expectedHash = hashElement.GetString();
        if (string.IsNullOrWhiteSpace(version) || !Regex.IsMatch(version, "^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)$") ||
            expectedSize is < 1 or > 1_000_000_000 || string.IsNullOrWhiteSpace(expectedHash) || !Regex.IsMatch(expectedHash, "^[0-9a-fA-F]{64}$"))
            throw new ChartAppManifestException("manifest version, size, or sha256 is invalid.");

        if (await _db.SoftwareReleases.AnyAsync(r => r.Product == Product && r.Version == version, ct))
            throw new ReleaseVersionAlreadyExistsException(Product, version);

        string key;
        try
        {
            key = await _storage.SaveAsync(Product, version, artifact, ct);
        }
        catch (ArtifactAlreadyExistsException)
        {
            throw new ReleaseVersionAlreadyExistsException(Product, version);
        }
        try
        {
            var actualSize = _storage.GetLength(key);
            using var stored = _storage.OpenRead(key);
            var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(stored, ct)).ToLowerInvariant();
            if (actualSize != expectedSize || !string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new ChartAppManifestException("manifest size or sha256 does not match the uploaded zip.");

            var release = new SoftwareRelease
            {
                Product = Product, Version = version, Channel = channel, Status = ReleaseStatus.Draft,
                ReleaseNotes = notes.GetString(),
                ArtifactUrl = key, ArtifactSha256 = actualHash, ArtifactSizeBytes = actualSize,
                ManifestJson = string.Empty, SignatureBase64 = string.Empty,
                OriginalManifestBytes = manifestBytes, OriginalSignatureBytes = signatureBytes,
                Commit = commit.GetString(), MadeAtUtc = madeAt.UtcDateTime,
                ServerLevel = level, MinimumDatabaseSchemaVersion = 0, MaximumDatabaseSchemaVersion = 0,
            };
            _db.SoftwareReleases.Add(release);
            await _db.SaveChangesAsync(ct);
            await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.ReleaseCreated, "SoftwareRelease", release.Id.ToString(), ct: ct);
            return release;
        }
        catch
        {
            _storage.Delete(key);
            throw;
        }
    }
}

public sealed class ChartAppManifestException(string message) : Exception(message);
