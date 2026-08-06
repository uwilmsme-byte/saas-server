using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.Shared.Dto;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hubone.LocalAgent.Support;

/// <summary>
/// 중앙의 새 진단/원격조치 요청을 주기적으로 폴링해 로컬 저장소에 반영한다. 중앙이 장비에 접속하는
/// 경로는 없다 — 이 워커만 outbound HTTPS로 중앙에 묻는다. 승인 대기 상태로 전환된 요청은 다음
/// approve/reject를 로컬 UI가 호출할 때까지 SupportRequestStore에 남아 재시작에도 살아남는다.
/// </summary>
public sealed class SupportPollingWorker : BackgroundService
{
    private readonly LocalAgentOptions _options;
    private readonly ControlPlaneApiClient _apiClient;
    private readonly DeviceCredentialStore _credentialStore;
    private readonly SupportRequestStore _store;
    private readonly ILogger<SupportPollingWorker> _logger;

    public SupportPollingWorker(
        IOptions<LocalAgentOptions> options, ControlPlaneApiClient apiClient, DeviceCredentialStore credentialStore,
        SupportRequestStore store, ILogger<SupportPollingWorker> logger)
    {
        _options = options.Value;
        _apiClient = apiClient;
        _credentialStore = credentialStore;
        _store = store;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _store.InitializeAsync(stoppingToken);

        var interval = TimeSpan.FromSeconds(Math.Max(30, _options.SupportPollIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Support request poll tick failed; will retry next cycle.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var credential = _credentialStore.Load();
        if (credential is null)
        {
            return; // 아직 enroll 전.
        }

        var pending = await _apiClient.GetPendingSupportRequestsAsync(credential.DeviceId, credential.Credential, ct);

        foreach (var request in pending.DiagnosticRequests)
        {
            await _store.UpsertDiagnosticRequestAsync(new LocalDiagnosticRequest(
                request.RequestId, request.ProfileCode, request.ReasonCode, request.MessageToClinic,
                request.RequestedAtUtc, request.ExpiresAtUtc, "PendingApproval"), ct);

            // Delivered(폴링으로 이미 확인)→AwaitingClinicApproval — 로컬 UI에 이제부터 노출된다는 뜻이다.
            // 이미 AwaitingClinicApproval인 요청에 다시 보내는 것은 서버가 InvalidStateTransition으로 무시/거부하므로
            // best-effort로만 시도한다(승인/거부 흐름의 정확성에 영향 없음 — 상태 자체는 서버가 갖고 있다).
            try
            {
                await _apiClient.UpdateDiagnosticStatusAsync(credential.DeviceId, credential.Credential, request.RequestId,
                    new DiagnosticRequestStatusUpdateRequest { Status = "AwaitingClinicApproval" }, ct);
            }
            catch (ControlPlaneApiException)
            {
                // 이미 AwaitingClinicApproval이거나 그 이후 상태로 넘어간 경우 — 무해하다.
            }
        }

        foreach (var action in pending.RemoteActions)
        {
            await _store.UpsertRemoteActionAsync(new LocalRemoteAction(
                action.ActionId, action.ActionCode, action.ParametersJson,
                action.RequestedAtUtc, action.ExpiresAtUtc, "PendingApproval"), ct);

            try
            {
                await _apiClient.UpdateRemoteActionStatusAsync(credential.DeviceId, credential.Credential, action.ActionId,
                    new RemoteActionStatusUpdateRequest { Status = "AwaitingClinicApproval" }, ct);
            }
            catch (ControlPlaneApiException)
            {
            }
        }
    }
}
