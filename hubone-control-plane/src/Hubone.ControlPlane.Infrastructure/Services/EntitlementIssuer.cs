using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Crypto;
using Hubone.Shared.Entitlements;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Infrastructure.Services;

/// <summary>
/// Tenant의 Subscription + FeatureEntitlement 레코드를 기준으로 entitlement payload를 구성하고 서명한다.
/// 만료/grace 판단 자체는 여기서 하지 않는다 — 그건 Shared.EntitlementEvaluator가
/// (issuedAt/expiresAt + grace period + 조회 시점)을 기준으로 API/LocalAgent 양쪽에서 동일하게 수행한다.
/// 이 클래스는 "지금 시점의 명목상 feature map과 만료 시각"만 만든다.
/// </summary>
public sealed class EntitlementIssuer : IEntitlementIssuer
{
    private readonly ControlPlaneDbContext _db;
    private readonly ControlPlaneOptions _options;
    private readonly Ed25519Signer _signer;

    public EntitlementIssuer(ControlPlaneDbContext db, IOptions<ControlPlaneOptions> options, Ed25519Signer signer)
    {
        _db = db;
        _options = options.Value;
        _signer = signer;
    }

    public async Task<(IReadOnlyDictionary<string, bool> Features, string PlanCode, DateTime ExpiresAtUtc)> ComputeTenantEntitlementBasisAsync(
        Guid tenantId, DateTime nowUtc, CancellationToken ct = default)
    {
        var subscription = await _db.Subscriptions
            .Where(s => s.TenantId == tenantId)
            .OrderByDescending(s => s.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        var overrides = await _db.FeatureEntitlements
            .Where(f => f.TenantId == tenantId)
            .ToListAsync(ct);

        var features = new Dictionary<string, bool>();
        foreach (var code in FeatureCodes.All)
        {
            features[code] = code == FeatureCodes.CoreLocalOperations;
        }

        foreach (var fe in overrides)
        {
            var withinWindow = (!fe.StartsAtUtc.HasValue || nowUtc >= fe.StartsAtUtc.Value)
                && (!fe.EndsAtUtc.HasValue || nowUtc <= fe.EndsAtUtc.Value);
            features[fe.FeatureCode] = withinWindow && fe.IsEnabled;
        }

        // core.local_operations는 어떤 override로도 꺼질 수 없다.
        features[FeatureCodes.CoreLocalOperations] = true;

        var expiresAtUtc = subscription?.EndsAtUtc ?? nowUtc.AddDays(_options.DefaultEntitlementTtlDays);
        var planCode = subscription?.PlanCode ?? "none";

        return (features, planCode, expiresAtUtc);
    }

    public async Task<EntitlementPayload> BuildPayloadAsync(Device device, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var (features, planCode, expiresAtUtc) = await ComputeTenantEntitlementBasisAsync(device.TenantId, now, ct);

        return new EntitlementPayload
        {
            TenantId = device.TenantId,
            SiteId = device.SiteId,
            DeviceId = device.Id,
            IssuedAtUtc = now,
            ExpiresAtUtc = expiresAtUtc,
            PlanCode = planCode,
            Features = new Dictionary<string, bool>(features),
        };
    }

    public SignedEntitlement Sign(EntitlementPayload payload)
    {
        var bytes = EntitlementJson.GetCanonicalBytes(payload);
        var signature = _signer.Sign(bytes);
        return new SignedEntitlement
        {
            Payload = payload,
            SignatureBase64 = Convert.ToBase64String(signature),
        };
    }

    public async Task<SignedEntitlement> IssueAsync(Device device, CancellationToken ct = default)
    {
        var payload = await BuildPayloadAsync(device, ct);
        return Sign(payload);
    }
}
