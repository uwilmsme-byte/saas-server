using Hubone.LocalAgent.Options;
using Hubone.LocalAgent.Security;
using Hubone.LocalAgent.Services;
using Hubone.LocalAgent.Usage;
using Hubone.Shared.Crypto;
using Hubone.Shared.Dto;
using Hubone.Shared.Entitlements;
using Hubone.Shared.Usage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hubone.LocalAgent.Tests;

/// <summary>
/// 중앙 SaaS 장애 상황에서도 usage authorization 호출 자체가 멈추거나 예외를 던지지 않고
/// (=HUBONE 앱을 블로킹하지 않고) 로컬 판단으로 신속히 응답한다는 것을 검증한다.
/// </summary>
public class LocalUsageAuthorizationServiceTests : IDisposable
{
    private readonly string _credentialPath = Path.Combine(Path.GetTempPath(), $"cred-{Guid.NewGuid():N}.json");
    private readonly string _entitlementCachePath = Path.Combine(Path.GetTempPath(), $"entitlement-{Guid.NewGuid():N}.json");
    private readonly string _policyCachePath = Path.Combine(Path.GetTempPath(), $"policy-{Guid.NewGuid():N}.json");
    private readonly string _queueDbPath = Path.Combine(Path.GetTempPath(), $"queue-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        foreach (var path in new[] { _credentialPath, _entitlementCachePath, _policyCachePath, _queueDbPath, _queueDbPath + "-wal", _queueDbPath + "-shm" })
        {
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch { /* best effort */ }
            }
        }
    }

    private sealed class AlwaysThrowsHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("simulated Control Plane outage");
    }

    private const string FeatureCode = "messaging.advanced";
    private const string ServiceCode = "messaging.sms.count";

    private async Task<LocalUsageAuthorizationService> BuildServiceAsync(
        bool serviceSupportsOffline, decimal includedQuantity, decimal offlineEmergencyAllowance, decimal alreadyConsumed)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new LocalAgentOptions
        {
            ControlPlaneBaseUrl = "https://control-plane.invalid/",
            SigningPublicKeyBase64 = "unused",
            CredentialFilePath = _credentialPath,
            EntitlementCacheFilePath = _entitlementCachePath,
            UsagePolicyCacheFilePath = _policyCachePath,
            UsageQueueDbPath = _queueDbPath,
            GracePeriodDays = 30,
            LocalUsageAuthorizationTtlMinutes = 10,
        });

        var deviceId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        // 1) device credential 저장 (enroll이 이미 끝난 상태를 흉내).
        var credentialStore = new DeviceCredentialStore(_credentialPath, NullLogger<DeviceCredentialStore>.Instance);
        credentialStore.Save(new DeviceCredentialRecord(deviceId, tenantId, Guid.NewGuid(), "device-credential-secret"));

        // 2) 서명된 entitlement 캐시 저장 (messaging.advanced 활성).
        var (signer, _, publicKeyBase64) = Ed25519Signer.GenerateNew();
        var verifier = Ed25519Verifier.FromPublicKeyBase64(publicKeyBase64);
        var payload = new EntitlementPayload
        {
            TenantId = tenantId,
            SiteId = Guid.NewGuid(),
            DeviceId = deviceId,
            IssuedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = DateTime.UtcNow.AddDays(30),
            PlanCode = "beta",
            Features = new Dictionary<string, bool> { [FeatureCodes.CoreLocalOperations] = true, [FeatureCode] = true },
        };
        var signature = Convert.ToBase64String(signer.Sign(EntitlementJson.GetCanonicalBytes(payload)));
        var entitlementCacheStore = new EntitlementCacheStore(_entitlementCachePath, verifier, NullLogger<EntitlementCacheStore>.Instance);
        entitlementCacheStore.Save(new SignedEntitlement { Payload = payload, SignatureBase64 = signature });

        // 3) 마지막으로 받은 usage policy 캐시 저장.
        var policyCacheStore = new LocalUsagePolicyCacheStore(_policyCachePath, NullLogger<LocalUsagePolicyCacheStore>.Instance);
        policyCacheStore.Save(new UsagePolicyResponse
        {
            PeriodStartUtc = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc),
            Services = new List<UsageServicePolicyDto>
            {
                new()
                {
                    ServiceCode = ServiceCode, Unit = "count", IsEnabled = true,
                    IncludedQuantity = includedQuantity, HardLimitQuantity = includedQuantity + offlineEmergencyAllowance + 1000,
                    OverageAllowed = true, OfflineEmergencyAllowance = offlineEmergencyAllowance,
                    SupportsOfflineAllowance = serviceSupportsOffline, RequiredFeatureCode = FeatureCode,
                    ConsumedQuantity = alreadyConsumed, RemainingQuantity = includedQuantity - alreadyConsumed, Status = "Normal",
                },
            },
        });

        // 4) 로컬 큐 준비.
        var queueStore = new UsageQueueStore(options.Value, NullLogger<UsageQueueStore>.Instance);
        await queueStore.InitializeAsync();

        // 5) 항상 실패하는 HttpClient로 "중앙 SaaS 장애"를 흉내.
        var httpClient = new HttpClient(new AlwaysThrowsHandler()) { BaseAddress = new Uri("https://control-plane.invalid/") };
        var apiClient = new ControlPlaneApiClient(httpClient, NullLogger<ControlPlaneApiClient>.Instance);

        return new LocalUsageAuthorizationService(
            apiClient, credentialStore, entitlementCacheStore, policyCacheStore, queueStore, options,
            NullLogger<LocalUsageAuthorizationService>.Instance);
    }

    [Fact]
    public async Task CentralUnreachable_DoesNotThrow_AndRespondsPromptlyWithOfflineDecision()
    {
        var service = await BuildServiceAsync(serviceSupportsOffline: true, includedQuantity: 100, offlineEmergencyAllowance: 20, alreadyConsumed: 50);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var response = await service.AuthorizeAsync(new UsageAuthorizationRequest { ServiceCode = ServiceCode, RequestedQuantity = 10 }, CancellationToken.None);
        stopwatch.Stop();

        Assert.Equal(nameof(UsageAuthorizationDecision.ApprovedOffline), response.Decision);
        Assert.True(response.IsOfflineDecision);
        // 온라인 시도 타임아웃(최대 8초)을 감안해도 예외 없이, 서비스 자체가 멈추지 않고 응답을 완료해야 한다.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"Took too long: {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task Offline_ServiceDoesNotSupportOfflineAllowance_IsDenied_WhenCentralUnreachable()
    {
        // "중앙을 통해 대신 결제/중계"되는 서비스는 접속이 끊기면 무조건 거부되어야 한다(잔여 포함량과 무관).
        var service = await BuildServiceAsync(serviceSupportsOffline: false, includedQuantity: 1000, offlineEmergencyAllowance: 0, alreadyConsumed: 0);

        var response = await service.AuthorizeAsync(new UsageAuthorizationRequest { ServiceCode = ServiceCode, RequestedQuantity = 1 }, CancellationToken.None);

        Assert.Equal(nameof(UsageAuthorizationDecision.Denied), response.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.OfflineNotSupportedForService, response.ReasonCode);
    }

    [Fact]
    public async Task Offline_ExceedsEmergencyAllowance_IsDenied_ForThatServiceOnly()
    {
        var service = await BuildServiceAsync(serviceSupportsOffline: true, includedQuantity: 100, offlineEmergencyAllowance: 10, alreadyConsumed: 105);

        var response = await service.AuthorizeAsync(new UsageAuthorizationRequest { ServiceCode = ServiceCode, RequestedQuantity = 10 }, CancellationToken.None);

        Assert.Equal(nameof(UsageAuthorizationDecision.Denied), response.Decision);
        Assert.Equal(UsageAuthorizationReasonCodes.OfflineEmergencyAllowanceExceeded, response.ReasonCode);
    }

    [Fact]
    public async Task Report_EnqueuesUsageEventLocally_ForLaterSync()
    {
        var service = await BuildServiceAsync(serviceSupportsOffline: true, includedQuantity: 100, offlineEmergencyAllowance: 20, alreadyConsumed: 0);

        var auth = await service.AuthorizeAsync(new UsageAuthorizationRequest { ServiceCode = ServiceCode, RequestedQuantity = 5 }, CancellationToken.None);
        Assert.Equal(nameof(UsageAuthorizationDecision.ApprovedOffline), auth.Decision);

        var report = await service.ReportAsync(auth.AuthorizationId, new UsageCompletionRequest { ActualQuantity = 5, Outcome = "Succeeded" }, CancellationToken.None);

        Assert.Equal("Accepted", report.Status);

        // 같은 authorizationId로 재시도해도(HTTP 재전송 흉내) 같은 EventId가 나와야 한다 — 로컬 큐 idempotency.
        var retryReport = await service.ReportAsync(auth.AuthorizationId, new UsageCompletionRequest { ActualQuantity = 5, Outcome = "Succeeded" }, CancellationToken.None);
        Assert.Equal(report.EventId, retryReport.EventId);
    }
}
