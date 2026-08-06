using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.Shared.Entitlements;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

/// <summary>
/// "이 서비스에 필요한 FeatureCode entitlement가 지금 활성인가"를 1단계의
/// EntitlementIssuer/EntitlementEvaluator를 재사용해 판단한다 — entitlement 판단 로직을
/// 사용량 쪽에서 새로 만들지 않는다.
/// </summary>
public sealed class UsageEntitlementGate
{
    private readonly IEntitlementIssuer _entitlementIssuer;
    private readonly ControlPlaneOptions _options;

    public UsageEntitlementGate(IEntitlementIssuer entitlementIssuer, IOptions<ControlPlaneOptions> options)
    {
        _entitlementIssuer = entitlementIssuer;
        _options = options.Value;
    }

    public async Task<bool> IsFeatureActiveAsync(Guid tenantId, string? requiredFeatureCode, DateTime nowUtc, CancellationToken ct = default)
    {
        if (requiredFeatureCode is null)
        {
            return true;
        }

        var (features, _, expiresAtUtc) = await _entitlementIssuer.ComputeTenantEntitlementBasisAsync(tenantId, nowUtc, ct);
        var evaluation = EntitlementEvaluator.Evaluate(features, expiresAtUtc, TimeSpan.FromDays(_options.GracePeriodDays), nowUtc);
        return evaluation.EffectiveFeatures.TryGetValue(requiredFeatureCode, out var active) && active;
    }
}
