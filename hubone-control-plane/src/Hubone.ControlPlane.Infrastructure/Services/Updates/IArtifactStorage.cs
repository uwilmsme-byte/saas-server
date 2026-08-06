namespace Hubone.ControlPlane.Infrastructure.Services.Updates;

/// <summary>
/// Release artifact 저장소 추상화. 초기 구현은 로컬 파일 시스템이며, 운영 배포 시
/// S3/Azure Blob 등 실제 immutable object storage로 교체하기 쉽게 인터페이스로 분리했다.
/// </summary>
public interface IArtifactStorage
{
    /// <summary>artifact를 저장하고 storage key(=SoftwareRelease.ArtifactUrl에 저장되는 값)를 반환한다.</summary>
    Task<string> SaveAsync(string product, string version, Stream content, CancellationToken ct = default);

    /// <summary>짧은 유효기간의 presigned 다운로드 URL을 발급한다.</summary>
    string CreatePresignedDownloadUrl(string storageKey, TimeSpan ttl);

    /// <summary>presigned URL의 서명/만료를 검증하고, 유효하면 storage key를 반환한다.</summary>
    bool TryValidateDownloadToken(string storageKey, long expiresAtUnixSeconds, string signatureBase64Url, out string reason);

    Stream OpenRead(string storageKey);
    long GetLength(string storageKey);
}
