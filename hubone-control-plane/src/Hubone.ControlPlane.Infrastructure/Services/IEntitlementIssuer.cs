using Hubone.ControlPlane.Domain;
using Hubone.Shared.Entitlements;

namespace Hubone.ControlPlane.Infrastructure.Services;

public interface IEntitlementIssuer
{
    /// <summary>Tenant의 Subscription/FeatureEntitlement로부터 서명 전 raw payload를 구성한다.</summary>
    Task<EntitlementPayload> BuildPayloadAsync(Device device, CancellationToken ct = default);

    /// <summary>payload에 Ed25519 서명을 붙인다.</summary>
    SignedEntitlement Sign(EntitlementPayload payload);

    /// <summary>BuildPayloadAsync + Sign.</summary>
    Task<SignedEntitlement> IssueAsync(Device device, CancellationToken ct = default);

    /// <summary>
    /// device 없이 tenant 단위로 raw feature map을 계산한다 (운영자 API의 entitlement 조회/수정 화면용).
    /// </summary>
    Task<(IReadOnlyDictionary<string, bool> Features, string PlanCode, DateTime ExpiresAtUtc)> ComputeTenantEntitlementBasisAsync(
        Guid tenantId, DateTime nowUtc, CancellationToken ct = default);
}
