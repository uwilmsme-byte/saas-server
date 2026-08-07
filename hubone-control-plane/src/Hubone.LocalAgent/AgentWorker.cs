using Hubone.LocalAgent.Diagnostics;
using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.LocalAgent.Usage;
using Hubone.Shared.Dto;
using Hubone.Shared.Entitlements;
using Microsoft.Extensions.Options;

namespace Hubone.LocalAgent;

/// <summary>
/// HUBONE Local Agent 메인 루프: 최초 enrollment, 주기적 heartbeat, 주기적 entitlement 갱신,
/// 오프라인 시 마지막 검증된 캐시 사용, 접속 실패 시 exponential backoff.
/// </summary>
public sealed class AgentWorker : BackgroundService
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(30);

    private readonly LocalAgentOptions _options;
    private readonly ControlPlaneApiClient _apiClient;
    private readonly DeviceCredentialStore _credentialStore;
    private readonly EntitlementCacheStore _entitlementCacheStore;
    private readonly SystemStatusCollector _statusCollector;
    private readonly UsageQueueStore _usageQueueStore;
    private readonly UsageQueueSyncWorker _usageQueueSyncWorker;
    private readonly ILogger<AgentWorker> _logger;
    private readonly ExponentialBackoff _backoff;

    private DeviceCredentialRecord? _credential;
    private DateTime _nextHeartbeatDueUtc = DateTime.MinValue;
    private DateTime _nextEntitlementRefreshDueUtc = DateTime.MinValue;

    public AgentWorker(
        IOptions<LocalAgentOptions> options,
        ControlPlaneApiClient apiClient,
        DeviceCredentialStore credentialStore,
        EntitlementCacheStore entitlementCacheStore,
        SystemStatusCollector statusCollector,
        UsageQueueStore usageQueueStore,
        UsageQueueSyncWorker usageQueueSyncWorker,
        ILogger<AgentWorker> logger)
    {
        _options = options.Value;
        _apiClient = apiClient;
        _credentialStore = credentialStore;
        _entitlementCacheStore = entitlementCacheStore;
        _statusCollector = statusCollector;
        _usageQueueStore = usageQueueStore;
        _usageQueueSyncWorker = usageQueueSyncWorker;
        _logger = logger;
        _backoff = new ExponentialBackoff(
            TimeSpan.FromSeconds(_options.BackoffBaseSeconds),
            TimeSpan.FromSeconds(_options.BackoffMaxSeconds));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("HUBONE Local Agent starting. version={AgentVersion} controlPlane={BaseUrl}",
            _options.AgentVersion, _options.ControlPlaneBaseUrl);

        _credential = _credentialStore.Load();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_credential is null)
                {
                    await TryEnrollAsync(stoppingToken);
                }
                else
                {
                    await RunSteadyStateTickAsync(stoppingToken);
                }

                _backoff.Reset();
                await Task.Delay(TickInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // 중앙 접속 실패든 다른 일시적 오류든, 서비스 자체는 절대 죽지 않고 backoff 후 재시도한다.
                var delay = _backoff.NextDelay();
                _logger.LogError(ex, "AgentWorker tick failed; will retry in {DelaySeconds:F0}s. errorCode={ErrorCode}",
                    delay.TotalSeconds, HuboneErrorCodes.CentralApiUnreachable);
                WriteStatusSnapshot(lastResult: "error", lastResultDetail: ex.Message);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private async Task TryEnrollAsync(CancellationToken ct)
    {
        if (!File.Exists(_options.EnrollmentTokenFilePath))
        {
            _logger.LogDebug("Not enrolled yet and no enrollment token file found at {Path}; waiting.", _options.EnrollmentTokenFilePath);
            return;
        }

        var token = (await File.ReadAllTextAsync(_options.EnrollmentTokenFilePath, ct)).Trim();
        if (string.IsNullOrEmpty(token))
        {
            _logger.LogWarning("Enrollment token file at {Path} is empty.", _options.EnrollmentTokenFilePath);
            return;
        }

        var response = await _apiClient.EnrollAsync(new EnrollRequest
        {
            EnrollmentToken = token,
            Hostname = Environment.MachineName,
            OsDescription = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            AgentVersion = _options.AgentVersion,
            DeviceType = "Server",
        }, ct);

        _credential = new DeviceCredentialRecord(response.DeviceId, response.TenantId, response.SiteId, response.DeviceCredential);
        _credentialStore.Save(_credential);

        // 등록 토큰은 1회용이므로 사용 후 파일을 제거해 재사용 시도를 원천 차단한다.
        try
        {
            File.Delete(_options.EnrollmentTokenFilePath);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Enrolled successfully but failed to delete used enrollment token file.");
        }

        _logger.LogInformation("Enrolled successfully as device {DeviceId}.", response.DeviceId);
        WriteStatusSnapshot(lastResult: "enrolled");
    }

    private async Task RunSteadyStateTickAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var credential = _credential!;

        if (now >= _nextHeartbeatDueUtc)
        {
            await SendHeartbeatAsync(credential, ct);
            _nextHeartbeatDueUtc = DateTime.UtcNow.AddSeconds(_options.HeartbeatIntervalSeconds);
        }

        if (now >= _nextEntitlementRefreshDueUtc)
        {
            await RefreshEntitlementAsync(credential, ct);
            _nextEntitlementRefreshDueUtc = DateTime.UtcNow.AddSeconds(_options.EntitlementRefreshIntervalSeconds);
        }
    }

    private async Task SendHeartbeatAsync(DeviceCredentialRecord credential, CancellationToken ct)
    {
        var payload = await _statusCollector.CollectAsync(ct);

        var (queueLength, oldestPendingAtUtc) = await _usageQueueStore.GetQueueSummaryAsync(ct);
        payload.UsageQueueLength = queueLength;
        payload.UsageQueueOldestPendingAtUtc = oldestPendingAtUtc;
        payload.UsageLastSyncSuccessAtUtc = _usageQueueSyncWorker.LastSyncSuccessAtUtc;

        await _apiClient.SendHeartbeatAsync(credential.DeviceId, credential.Credential, payload, ct);
        _logger.LogInformation("Heartbeat sent. health={Health} usageQueueLength={QueueLength}", payload.HealthStatus, queueLength);
        WriteStatusSnapshot(lastResult: "ok", isHeartbeat: true);
    }

    private async Task RefreshEntitlementAsync(DeviceCredentialRecord credential, CancellationToken ct)
    {
        var signed = await _apiClient.GetEntitlementAsync(credential.DeviceId, credential.Credential, ct);

        if (!_entitlementCacheStore.Verify(signed))
        {
            // Shared.EntitlementJson 정합성 규약이 API/Agent 사이에서 어긋난 경우를 포함해,
            // 서명이 유효하지 않은 payload는 절대 신뢰하거나 캐시하지 않는다.
            _logger.LogError("Fetched entitlement failed signature verification; discarding. errorCode={ErrorCode}",
                HuboneErrorCodes.EntitlementSignatureInvalid);
            WriteStatusSnapshot(lastResult: "signature_invalid", isEntitlement: true);
            return;
        }

        _entitlementCacheStore.Save(signed);
        _logger.LogInformation("Entitlement refreshed and cached. planCode={PlanCode} expiresAtUtc={ExpiresAtUtc}",
            signed.Payload.PlanCode, signed.Payload.ExpiresAtUtc);
        WriteStatusSnapshot(lastResult: "ok", isEntitlement: true);
    }

    private void WriteStatusSnapshot(string lastResult, bool isHeartbeat = false, bool isEntitlement = false, string? lastResultDetail = null)
    {
        try
        {
            var cached = _entitlementCacheStore.LoadVerified();
            var evaluatedStatus = "Unknown";
            var coreAvailable = true; // core.local_operations는 캐시 유무와 무관하게 항상 사용 가능해야 한다.
            DateTime? planExpiresAtUtc = null;
            DateTime? suspendsAtUtc = null;
            int? daysUntilSuspension = null;

            if (cached is not null)
            {
                var gracePeriod = TimeSpan.FromDays(_options.GracePeriodDays);
                var evaluation = EntitlementEvaluator.Evaluate(cached.Payload, gracePeriod, DateTime.UtcNow);
                evaluatedStatus = evaluation.Status.ToString();
                coreAvailable = evaluation.EffectiveFeatures.GetValueOrDefault(FeatureCodes.CoreLocalOperations, true);

                planExpiresAtUtc = cached.Payload.ExpiresAtUtc;
                suspendsAtUtc = cached.Payload.ExpiresAtUtc + gracePeriod;
                // Grace 상태일 때만 "며칠 후 정지"가 의미 있다 — Active면 아직 카운트다운이 아니고,
                // Expired면 이미 정지된 뒤라 남은 일수가 아니라 "이미 지났다"는 게 맞다.
                if (evaluation.Status == EvaluatedEntitlementStatus.Grace)
                {
                    daysUntilSuspension = Math.Max(0, (int)Math.Ceiling((suspendsAtUtc.Value - DateTime.UtcNow).TotalDays));
                }
            }

            var now = DateTime.UtcNow;
            var snapshot = new AgentStatusSnapshot(
                UpdatedAtUtc: now,
                Enrolled: _credential is not null,
                DeviceId: _credential?.DeviceId,
                LastHeartbeatResult: isHeartbeat ? lastResult : null,
                LastHeartbeatAtUtc: isHeartbeat ? now : null,
                LastEntitlementRefreshResult: isEntitlement ? lastResult : null,
                LastEntitlementRefreshAtUtc: isEntitlement ? now : null,
                EvaluatedEntitlementStatus: evaluatedStatus,
                CoreLocalOperationsAvailable: coreAvailable,
                PlanExpiresAtUtc: planExpiresAtUtc,
                SuspendsAtUtc: suspendsAtUtc,
                DaysUntilSuspension: daysUntilSuspension);

            AgentStatusFileWriter.Write(_options.StatusFilePath, snapshot);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write local agent status file at {Path}.", _options.StatusFilePath);
        }
    }
}
