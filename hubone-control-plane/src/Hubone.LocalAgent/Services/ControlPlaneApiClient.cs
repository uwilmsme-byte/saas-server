using System.Net.Http.Json;
using Hubone.Shared.Dto;
using Hubone.Shared.Entitlements;
using Microsoft.Extensions.Logging;

namespace Hubone.LocalAgent.Services;

/// <summary>
/// Control Plane Device API에 대한 HTTP 클라이언트. 항상 outbound HTTPS 요청만 만든다
/// (중앙에서 병원 장비로 접속하는 경로는 존재하지 않는다).
/// </summary>
public sealed class ControlPlaneApiClient
{
    private readonly HttpClient _http;
    private readonly ILogger<ControlPlaneApiClient> _logger;

    public ControlPlaneApiClient(HttpClient http, ILogger<ControlPlaneApiClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<EnrollResponse> EnrollAsync(EnrollRequest request, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync("api/devices/enroll", request, ct);
        await EnsureSuccessAsync(response, "enroll", ct);
        return (await response.Content.ReadFromJsonAsync<EnrollResponse>(cancellationToken: ct))!;
    }

    public async Task<HeartbeatResponse> SendHeartbeatAsync(Guid deviceId, string credential, HeartbeatRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "api/devices/heartbeat")
        {
            Content = JsonContent.Create(request),
        };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "heartbeat", ct);
        return (await response.Content.ReadFromJsonAsync<HeartbeatResponse>(cancellationToken: ct))!;
    }

    public async Task<SignedEntitlement> GetEntitlementAsync(Guid deviceId, string credential, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, "api/devices/entitlement");
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "entitlement", ct);
        return (await response.Content.ReadFromJsonAsync<SignedEntitlement>(EntitlementJson.Options, ct))!;
    }

    public async Task<DeviceConfigResponse> GetConfigAsync(Guid deviceId, string credential, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, "api/devices/config");
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "config", ct);
        return (await response.Content.ReadFromJsonAsync<DeviceConfigResponse>(cancellationToken: ct))!;
    }

    private static void AddDeviceAuth(HttpRequestMessage request, Guid deviceId, string credential)
    {
        request.Headers.Add(DeviceAuthHeaders.DeviceId, deviceId.ToString());
        request.Headers.Add(DeviceAuthHeaders.DeviceCredential, credential);
    }

    private async Task EnsureSuccessAsync(HttpResponseMessage response, string operation, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        _logger.LogError(
            "Control Plane {Operation} call failed with {StatusCode}. errorCode={ErrorCode} body={Body}",
            operation, (int)response.StatusCode, HuboneErrorCodes.CentralApiUnreachable, Truncate(body, 500));
        throw new ControlPlaneApiException(operation, response.StatusCode, body);
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength] + "...";
}

public sealed class ControlPlaneApiException : Exception
{
    public string Operation { get; }
    public System.Net.HttpStatusCode StatusCode { get; }

    public ControlPlaneApiException(string operation, System.Net.HttpStatusCode statusCode, string body)
        : base($"Control Plane call '{operation}' failed with {(int)statusCode}: {body}")
    {
        Operation = operation;
        StatusCode = statusCode;
    }
}
