namespace Hubone.Updater.Services;

public sealed class HttpArtifactDownloader : IArtifactDownloader
{
    private readonly HttpClient _httpClient;

    public HttpArtifactDownloader(HttpClient httpClient) => _httpClient = httpClient;

    public async Task<string> DownloadToTempFileAsync(string artifactUrl, CancellationToken ct = default)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"hubone-artifact-{Guid.NewGuid():N}.download");

        using var response = await _httpClient.GetAsync(artifactUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        await using var httpStream = await response.Content.ReadAsStreamAsync(ct);
        await using (var fileStream = File.Create(tempPath))
        {
            await httpStream.CopyToAsync(fileStream, ct);
        }

        return tempPath;
    }
}
