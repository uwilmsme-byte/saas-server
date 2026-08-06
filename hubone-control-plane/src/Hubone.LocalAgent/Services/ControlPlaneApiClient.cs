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

    // --- 2단계: 사용량 계량 ---

    public async Task<UsageEventBatchResponse> SendUsageEventBatchAsync(Guid deviceId, string credential, UsageEventBatchRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "api/devices/usage-events/batch")
        {
            Content = JsonContent.Create(request),
        };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "usage-events-batch", ct);
        return (await response.Content.ReadFromJsonAsync<UsageEventBatchResponse>(cancellationToken: ct))!;
    }

    public async Task<UsagePolicyResponse> GetUsagePolicyAsync(Guid deviceId, string credential, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, "api/devices/usage-policy");
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "usage-policy", ct);
        return (await response.Content.ReadFromJsonAsync<UsagePolicyResponse>(cancellationToken: ct))!;
    }

    /// <summary>
    /// 온라인 상태에서만 성공한다 — 중앙이 최신 소비량 기준으로 판단한 결과를 그 자리에서 받는다.
    /// 실패(타임아웃/네트워크 오류/5xx)하면 호출부가 오프라인 평가로 폴백해야 한다.
    /// </summary>
    public async Task<UsageAuthorizationResponse> CreateUsageAuthorizationAsync(Guid deviceId, string credential, UsageAuthorizationRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "api/devices/usage-authorizations")
        {
            Content = JsonContent.Create(request),
        };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "usage-authorizations", ct);
        return (await response.Content.ReadFromJsonAsync<UsageAuthorizationResponse>(cancellationToken: ct))!;
    }

    // --- 3단계: 안전한 원격 업데이트 ---

    public async Task<UpdatePlanResponse> GetUpdatePlanAsync(Guid deviceId, string credential, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, "api/devices/update-plan");
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "update-plan", ct);
        return (await response.Content.ReadFromJsonAsync<UpdatePlanResponse>(cancellationToken: ct))!;
    }

    public async Task ReportUpdateProgressAsync(Guid deviceId, string credential, Guid attemptId, UpdateAttemptProgressRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"api/devices/update-attempts/{attemptId}/progress")
        {
            Content = JsonContent.Create(request),
        };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "update-attempt-progress", ct);
    }

    public async Task ReportUpdateCompleteAsync(Guid deviceId, string credential, Guid attemptId, UpdateAttemptCompleteRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"api/devices/update-attempts/{attemptId}/complete")
        {
            Content = JsonContent.Create(request),
        };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "update-attempt-complete", ct);
    }

    // --- 4단계: 병원 승인형 원격 진단/안전한 원격 지원 ---

    public async Task<PendingSupportRequestsResponse> GetPendingSupportRequestsAsync(Guid deviceId, string credential, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, "api/devices/support-requests");
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "support-requests", ct);
        return (await response.Content.ReadFromJsonAsync<PendingSupportRequestsResponse>(cancellationToken: ct))!;
    }

    public Task UpdateDiagnosticStatusAsync(Guid deviceId, string credential, Guid requestId, DiagnosticRequestStatusUpdateRequest request, CancellationToken ct)
        => PostNoContentAsync(deviceId, credential, $"api/devices/diagnostic-requests/{requestId}/status", request, "diagnostic-request-status", ct);

    public async Task<DiagnosticUploadUrlResponse> CreateDiagnosticUploadUrlAsync(Guid deviceId, string credential, Guid requestId, DiagnosticUploadUrlRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"api/devices/diagnostic-requests/{requestId}/upload-url")
        {
            Content = JsonContent.Create(request),
        };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "diagnostic-request-upload-url", ct);
        return (await response.Content.ReadFromJsonAsync<DiagnosticUploadUrlResponse>(cancellationToken: ct))!;
    }

    public async Task<DiagnosticCompleteResponse> CompleteDiagnosticAsync(Guid deviceId, string credential, Guid requestId, DiagnosticCompleteRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"api/devices/diagnostic-requests/{requestId}/complete")
        {
            Content = JsonContent.Create(request),
        };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "diagnostic-request-complete", ct);
        return (await response.Content.ReadFromJsonAsync<DiagnosticCompleteResponse>(cancellationToken: ct))!;
    }

    public Task UpdateRemoteActionStatusAsync(Guid deviceId, string credential, Guid actionId, RemoteActionStatusUpdateRequest request, CancellationToken ct)
        => PostNoContentAsync(deviceId, credential, $"api/devices/remote-actions/{actionId}/status", request, "remote-action-status", ct);

    public async Task<RemoteActionCompleteResponse> CompleteRemoteActionAsync(Guid deviceId, string credential, Guid actionId, RemoteActionCompleteRequest request, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"api/devices/remote-actions/{actionId}/complete")
        {
            Content = JsonContent.Create(request),
        };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, "remote-action-complete", ct);
        return (await response.Content.ReadFromJsonAsync<RemoteActionCompleteResponse>(cancellationToken: ct))!;
    }

    /// <summary>presigned 업로드 URL로 진단 번들 바이트를 그대로 전송한다. device credential은 쓰지 않는다(서명된 URL 자체가 인증).</summary>
    public async Task UploadDiagnosticBundleAsync(string uploadUrl, Stream content, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Put, new Uri(_http.BaseAddress!, uploadUrl))
        {
            Content = new StreamContent(content),
        };
        httpRequest.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");

        using var response = await _http.SendAsync(httpRequest, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new ControlPlaneApiException("diagnostic-bundle-upload", response.StatusCode, body);
        }
    }

    private async Task PostNoContentAsync<TRequest>(Guid deviceId, string credential, string path, TRequest body, string operationName, CancellationToken ct)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        AddDeviceAuth(httpRequest, deviceId, credential);

        using var response = await _http.SendAsync(httpRequest, ct);
        await EnsureSuccessAsync(response, operationName, ct);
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
