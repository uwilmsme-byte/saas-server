using System.Security.Cryptography;
using System.Text;
using Hubone.ControlPlane.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

/// <summary>
/// 로컬 파일 시스템 기반 artifact storage. presigned URL은 HMAC-SHA256 서명 토큰으로 흉내낸다
/// (storageKey + 만료시각을 서명) — 실제 S3/Blob의 presigned URL과 같은 성질(짧은 유효기간,
/// 위조 불가)을 제공하면서도 외부 클라우드 의존성 없이 개발/테스트가 가능하다.
/// </summary>
public sealed class LocalFileArtifactStorage : IArtifactStorage
{
    private readonly string _rootDirectory;
    private readonly byte[] _hmacKey;

    public LocalFileArtifactStorage(IOptions<ControlPlaneOptions> options, string rootDirectory)
    {
        _rootDirectory = rootDirectory;
        Directory.CreateDirectory(_rootDirectory);

        var seed = options.Value.UpdateSigningKeySeedBase64;
        // 별도의 시크릿을 새로 요구하지 않기 위해, 이미 필수로 설정되는 update signing key seed로부터
        // 파생한다(용도가 다른 HMAC 키이므로 안전 — 원래 서명 키 자체는 노출되지 않는다).
        _hmacKey = SHA256.HashData(Encoding.UTF8.GetBytes((string.IsNullOrEmpty(seed) ? "dev-fallback" : seed) + ":artifact-url"));
    }

    public async Task<string> SaveAsync(string product, string version, Stream content, CancellationToken ct = default)
    {
        var storageKey = $"{product}/{version}/artifact.bin";
        var path = ResolvePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var reservationPath = path + ".uploading";
        FileStream reservation;
        try
        {
            reservation = new FileStream(reservationPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) when (File.Exists(reservationPath) || File.Exists(path))
        {
            throw new ArtifactAlreadyExistsException(storageKey);
        }

        try
        {
            await using (reservation)
            {
                if (File.Exists(path)) throw new ArtifactAlreadyExistsException(storageKey);
                await using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await content.CopyToAsync(file, ct);
                    await file.FlushAsync(ct);
                }

                try
                {
                    File.Move(temporaryPath, path, overwrite: false);
                }
                catch (IOException) when (File.Exists(path))
                {
                    throw new ArtifactAlreadyExistsException(storageKey);
                }
            }
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            if (File.Exists(reservationPath)) File.Delete(reservationPath);
        }
        return storageKey;
    }

    public string CreatePresignedDownloadUrl(string storageKey, TimeSpan ttl)
    {
        var expiresAtUnixSeconds = DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds();
        var signature = Sign("download", storageKey, expiresAtUnixSeconds);
        var encodedKey = Uri.EscapeDataString(storageKey);
        return $"/api/devices/artifacts/download?key={encodedKey}&exp={expiresAtUnixSeconds}&sig={signature}";
    }

    public bool TryValidateDownloadToken(string storageKey, long expiresAtUnixSeconds, string signatureBase64Url, out string reason)
        => TryValidateToken("download", storageKey, expiresAtUnixSeconds, signatureBase64Url, out reason);

    public Stream OpenRead(string storageKey) => File.OpenRead(ResolvePath(storageKey));

    public long GetLength(string storageKey) => new FileInfo(ResolvePath(storageKey)).Length;

    public string BuildKey(params string[] segments)
    {
        var safeSegments = segments.Select(s => s.Replace("..", string.Empty).Trim('/', '\\'));
        return string.Join('/', safeSegments);
    }

    public string CreatePresignedUploadUrl(string storageKey, TimeSpan ttl)
    {
        var expiresAtUnixSeconds = DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds();
        var signature = Sign("upload", storageKey, expiresAtUnixSeconds);
        var encodedKey = Uri.EscapeDataString(storageKey);
        return $"/api/devices/artifacts/upload?key={encodedKey}&exp={expiresAtUnixSeconds}&sig={signature}";
    }

    public bool TryValidateUploadToken(string storageKey, long expiresAtUnixSeconds, string signatureBase64Url, out string reason)
        => TryValidateToken("upload", storageKey, expiresAtUnixSeconds, signatureBase64Url, out reason);

    public async Task SaveByKeyAsync(string storageKey, Stream content, CancellationToken ct = default)
    {
        var path = ResolvePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = File.Create(path);
        await content.CopyToAsync(file, ct);
    }

    public bool Exists(string storageKey) => File.Exists(ResolvePath(storageKey));

    public void Delete(string storageKey)
    {
        var path = ResolvePath(storageKey);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private bool TryValidateToken(string purpose, string storageKey, long expiresAtUnixSeconds, string signatureBase64Url, out string reason)
    {
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiresAtUnixSeconds)
        {
            reason = "EXPIRED";
            return false;
        }

        var expected = Sign(purpose, storageKey, expiresAtUnixSeconds);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signatureBase64Url)))
        {
            reason = "SIGNATURE_INVALID";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    // purpose(다운로드/업로드)를 서명에 포함시켜, 한 종류의 presigned URL을 다른 용도로 재사용할 수 없게 한다.
    private string Sign(string purpose, string storageKey, long expiresAtUnixSeconds)
    {
        using var hmac = new HMACSHA256(_hmacKey);
        var payload = Encoding.UTF8.GetBytes($"{purpose}|{storageKey}|{expiresAtUnixSeconds}");
        var hash = hmac.ComputeHash(payload);
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private string ResolvePath(string storageKey)
    {
        // storageKey는 항상 우리가 SaveAsync에서 생성한 값이지만, 방어적으로 경로 이탈을 막는다.
        var safeRelative = storageKey.Replace("..", string.Empty).TrimStart('/', '\\');
        return Path.Combine(_rootDirectory, safeRelative);
    }
}

public sealed class ArtifactAlreadyExistsException(string storageKey)
    : IOException($"Artifact already exists: {storageKey}");
