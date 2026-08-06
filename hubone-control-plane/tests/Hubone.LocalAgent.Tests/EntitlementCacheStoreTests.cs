using System.Text.Json;
using Hubone.LocalAgent.Security;
using Hubone.Shared.Crypto;
using Hubone.Shared.Entitlements;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hubone.LocalAgent.Tests;

public class EntitlementCacheStoreTests : IDisposable
{
    private readonly string _tempPath = Path.Combine(Path.GetTempPath(), $"hubone-entitlement-cache-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_tempPath))
        {
            File.Delete(_tempPath);
        }
    }

    private static SignedEntitlement CreateSigned(Ed25519Signer signer, Guid deviceId, DateTime expiresAtUtc, bool remoteUpdates = true)
    {
        var payload = new EntitlementPayload
        {
            TenantId = Guid.NewGuid(),
            SiteId = Guid.NewGuid(),
            DeviceId = deviceId,
            IssuedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = expiresAtUtc,
            PlanCode = "beta",
            Features = new Dictionary<string, bool>
            {
                [FeatureCodes.CoreLocalOperations] = true,
                [FeatureCodes.RemoteUpdates] = remoteUpdates,
            },
        };
        var bytes = EntitlementJson.GetCanonicalBytes(payload);
        var signature = Convert.ToBase64String(signer.Sign(bytes));
        return new SignedEntitlement { Payload = payload, SignatureBase64 = signature };
    }

    [Fact]
    public void ValidSignedEntitlement_CanBeSavedAndReloaded_EvenWithoutNetworkAccess()
    {
        var (signer, _, publicKeyBase64) = Ed25519Signer.GenerateNew();
        var verifier = Ed25519Verifier.FromPublicKeyBase64(publicKeyBase64);
        var store = new EntitlementCacheStore(_tempPath, verifier, NullLogger<EntitlementCacheStore>.Instance);

        var deviceId = Guid.NewGuid();
        var signed = CreateSigned(signer, deviceId, DateTime.UtcNow.AddDays(10));
        store.Save(signed);

        // "오프라인" 시나리오를 흉내: 새 store 인스턴스가 파일만 읽고 네트워크 호출은 전혀 하지 않는다.
        var offlineStore = new EntitlementCacheStore(_tempPath, verifier, NullLogger<EntitlementCacheStore>.Instance);
        var loaded = offlineStore.LoadVerified();

        Assert.NotNull(loaded);
        Assert.Equal(deviceId, loaded!.Payload.DeviceId);
        Assert.True(loaded.Payload.Features[FeatureCodes.RemoteUpdates]);
    }

    [Fact]
    public void TamperedCacheFile_IsRejectedBySignatureVerification()
    {
        var (signer, _, publicKeyBase64) = Ed25519Signer.GenerateNew();
        var verifier = Ed25519Verifier.FromPublicKeyBase64(publicKeyBase64);
        var store = new EntitlementCacheStore(_tempPath, verifier, NullLogger<EntitlementCacheStore>.Instance);

        var signed = CreateSigned(signer, Guid.NewGuid(), DateTime.UtcNow.AddDays(10), remoteUpdates: false);
        store.Save(signed);

        // 서명 없이 파일 내용만 직접 변조 (예: 공격자가 remote.updates를 true로 바꿔치기 시도).
        var json = File.ReadAllText(_tempPath);
        using var doc = JsonDocument.Parse(json);
        var tampered = json.Replace("\"remote.updates\":false", "\"remote.updates\":true");
        Assert.NotEqual(json, tampered); // 치환이 실제로 일어났는지 확인
        File.WriteAllText(_tempPath, tampered);

        var loaded = store.LoadVerified();

        Assert.Null(loaded);
    }

    [Fact]
    public void EntitlementSignedByDifferentKey_IsRejected()
    {
        var (attackerSigner, _, _) = Ed25519Signer.GenerateNew();
        var (_, _, realPublicKeyBase64) = Ed25519Signer.GenerateNew();
        var verifier = Ed25519Verifier.FromPublicKeyBase64(realPublicKeyBase64);
        var store = new EntitlementCacheStore(_tempPath, verifier, NullLogger<EntitlementCacheStore>.Instance);

        var forged = CreateSigned(attackerSigner, Guid.NewGuid(), DateTime.UtcNow.AddDays(10));

        Assert.Throws<InvalidOperationException>(() => store.Save(forged));
        Assert.False(File.Exists(_tempPath));
    }
}
