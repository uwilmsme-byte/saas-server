using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.Shared.Dto;
using Microsoft.Extensions.Options;

namespace Hubone.LocalAgent.Usage;

/// <summary>
/// 로컬 usage 큐를 주기적으로 중앙에 동기화하고, 오프라인 판단에 쓸 usage policy 캐시를 갱신한다.
/// 한 항목의 거부(Rejected)가 나머지 배치 전송을 막지 않고, 네트워크 실패는 exponential backoff로
/// 재시도하되 서비스 자체는 절대 죽지 않는다.
/// </summary>
public sealed class UsageQueueSyncWorker : BackgroundService
{
    private static readonly TimeSpan PruneInterval = TimeSpan.FromHours(6);

    private readonly LocalAgentOptions _options;
    private readonly ControlPlaneApiClient _apiClient;
    private readonly DeviceCredentialStore _credentialStore;
    private readonly UsageQueueStore _queueStore;
    private readonly LocalUsagePolicyCacheStore _policyCacheStore;
    private readonly ILogger<UsageQueueSyncWorker> _logger;
    private readonly ExponentialBackoff _backoff;

    private DateTime _lastPruneAtUtc = DateTime.MinValue;

    public DateTime? LastSyncSuccessAtUtc { get; private set; }

    public UsageQueueSyncWorker(
        IOptions<LocalAgentOptions> options,
        ControlPlaneApiClient apiClient,
        DeviceCredentialStore credentialStore,
        UsageQueueStore queueStore,
        LocalUsagePolicyCacheStore policyCacheStore,
        ILogger<UsageQueueSyncWorker> logger)
    {
        _options = options.Value;
        _apiClient = apiClient;
        _credentialStore = credentialStore;
        _queueStore = queueStore;
        _policyCacheStore = policyCacheStore;
        _logger = logger;
        _backoff = new ExponentialBackoff(TimeSpan.FromSeconds(_options.BackoffBaseSeconds), TimeSpan.FromSeconds(_options.BackoffMaxSeconds));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _queueStore.InitializeAsync(stoppingToken);

        var interval = TimeSpan.FromSeconds(_options.UsageQueueSyncIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SyncOnceAsync(stoppingToken);
                _backoff.Reset();
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                var delay = _backoff.NextDelay();
                _logger.LogError(ex,
                    "Usage queue sync tick failed; will retry in {DelaySeconds:F0}s. errorCode={ErrorCode}",
                    delay.TotalSeconds, HuboneErrorCodes.UsageQueueSyncFailure);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private async Task SyncOnceAsync(CancellationToken ct)
    {
        var credential = _credentialStore.Load();
        if (credential is null)
        {
            return; // 아직 enroll 전 — AgentWorker가 처리할 몫.
        }

        // usage policy 캐시 갱신 (실패해도 큐 동기화는 계속 시도한다).
        try
        {
            var policy = await _apiClient.GetUsagePolicyAsync(credential.DeviceId, credential.Credential, ct);
            _policyCacheStore.Save(policy);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ControlPlaneApiException)
        {
            _logger.LogWarning(ex, "Failed to refresh cached usage policy; keeping last known values.");
        }

        var batch = await _queueStore.GetDueBatchAsync(_options.UsageQueueBatchSize, DateTime.UtcNow, ct);
        if (batch.Count > 0)
        {
            var eventIds = batch.Select(b => b.EventId).ToList();
            await _queueStore.MarkSentAsync(eventIds, ct);

            var request = new UsageEventBatchRequest
            {
                Events = batch.Select(b => new UsageEventDto
                {
                    EventId = b.EventId,
                    ServiceCode = b.ServiceCode,
                    OccurredAtUtc = b.OccurredAtUtc,
                    Quantity = b.Quantity,
                    Unit = b.Unit,
                    Status = b.Status,
                    CorrelationId = b.CorrelationId,
                    MetadataJson = b.MetadataJson,
                }).ToList(),
            };

            try
            {
                var response = await _apiClient.SendUsageEventBatchAsync(credential.DeviceId, credential.Credential, request, ct);

                var acknowledged = response.AcceptedEventIds.Concat(response.AlreadyExistedEventIds).ToList();
                await _queueStore.MarkAcknowledgedAsync(acknowledged, ct);

                foreach (var rejection in response.Rejected)
                {
                    // 한 이벤트의 영구 거부가 나머지 배치를 막지 않는다 — 개별로 최종 상태 처리.
                    await _queueStore.MarkPermanentlyRejectedAsync(rejection.EventId, ct);
                    _logger.LogWarning("Usage event {EventId} permanently rejected by Control Plane: {ReasonCode}", rejection.EventId, rejection.ReasonCode);
                }

                LastSyncSuccessAtUtc = DateTime.UtcNow;
                _logger.LogInformation(
                    "Usage queue synced: {Accepted} accepted, {AlreadyExisted} already existed, {Rejected} rejected.",
                    response.AcceptedEventIds.Count, response.AlreadyExistedEventIds.Count, response.Rejected.Count);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ControlPlaneApiException)
            {
                // 전송 실패 — 방금 Sent로 표시한 항목들을 다시 재시도 대기 상태로 되돌린다.
                // 이 배치만의 attempts 기준 지수 backoff를 쓴다(worker 전체의 tick-level backoff와는 독립적으로).
                var maxAttempts = batch.Max(b => b.Attempts) + 1;
                var delaySeconds = Math.Min(_options.BackoffMaxSeconds, _options.BackoffBaseSeconds * Math.Pow(2, Math.Min(maxAttempts, 10)));
                var retryAt = DateTime.UtcNow.AddSeconds(delaySeconds);
                await _queueStore.MarkRetryScheduledAsync(eventIds, retryAt, ct);
                _logger.LogWarning(ex,
                    "Usage queue batch send failed for {Count} events; retry scheduled at {RetryAt:o}. errorCode={ErrorCode}",
                    eventIds.Count, retryAt, HuboneErrorCodes.UsageQueueSyncFailure);
            }
        }

        if (DateTime.UtcNow - _lastPruneAtUtc > PruneInterval)
        {
            await _queueStore.PruneOldAsync(_options.UsageQueueRetentionDays, ct);
            _lastPruneAtUtc = DateTime.UtcNow;
        }
    }
}
