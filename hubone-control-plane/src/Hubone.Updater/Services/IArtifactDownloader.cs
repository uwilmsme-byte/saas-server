namespace Hubone.Updater.Services;

public interface IArtifactDownloader
{
    /// <summary>artifact를 임시 파일로 내려받고 그 경로를 반환한다. 실패하면 예외를 던진다.</summary>
    Task<string> DownloadToTempFileAsync(string artifactUrl, CancellationToken ct = default);
}
