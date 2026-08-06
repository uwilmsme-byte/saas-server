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

    // --- 4단계: device → central 업로드 방향(진단 번들) 추가. release artifact와 저장소 자체는 공유하되
    //     방향이 반대이므로 별도의 presigned "업로드" 토큰 종류를 둔다(다운로드 토큰과 교차 사용 불가). ---

    /// <summary>storageKey를 임의로 구성한다(예: "diagnostics/{tenantId}/{bundleId}/bundle.zip"). 경로 이탈 문자는 제거.</summary>
    string BuildKey(params string[] segments);

    /// <summary>짧은 유효기간의 presigned 업로드 URL을 발급한다. 다운로드 토큰과는 서명 payload가 달라 교차 사용할 수 없다.</summary>
    string CreatePresignedUploadUrl(string storageKey, TimeSpan ttl);

    /// <summary>presigned 업로드 URL의 서명/만료를 검증한다.</summary>
    bool TryValidateUploadToken(string storageKey, long expiresAtUnixSeconds, string signatureBase64Url, out string reason);

    /// <summary>임의의 storageKey로 직접 저장한다(Save/Async처럼 product/version 규칙에 얽매이지 않음).</summary>
    Task SaveByKeyAsync(string storageKey, Stream content, CancellationToken ct = default);

    bool Exists(string storageKey);

    /// <summary>보존기간 만료 시 삭제(스케줄러) 또는 관리자 수동 삭제에 사용.</summary>
    void Delete(string storageKey);
}
