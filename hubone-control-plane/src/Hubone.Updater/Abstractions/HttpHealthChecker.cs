using Microsoft.Extensions.Logging;

namespace Hubone.Updater.Abstractions;

public sealed class HttpHealthChecker : IHealthChecker
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<HttpHealthChecker> _logger;

    public HttpHealthChecker(HttpClient httpClient, ILogger<HttpHealthChecker> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<bool> CheckAllAsync(string baseUrl, IReadOnlyCollection<string> endpoints, TimeSpan timeout, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        foreach (var endpoint in endpoints)
        {
            try
            {
                var url = baseUrl.TrimEnd('/') + "/" + endpoint.TrimStart('/');
                using var response = await _httpClient.GetAsync(url, cts.Token);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Health check endpoint {Url} returned {StatusCode}.", url, (int)response.StatusCode);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Health check endpoint {Endpoint} failed.", endpoint);
                return false;
            }
        }
        return true;
    }
}
