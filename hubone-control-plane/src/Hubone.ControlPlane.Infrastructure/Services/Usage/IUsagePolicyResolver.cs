using Hubone.ControlPlane.Domain.Usage;
using Hubone.Shared.Usage;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public interface IUsagePolicyResolver
{
    /// <summary>Tenant의 현재 구독 plan + TenantUsagePolicy override를 합쳐 모든 서비스의 유효 정책을 계산한다.</summary>
    Task<IReadOnlyList<UsagePolicySnapshot>> ResolveAllAsync(Guid tenantId, DateTime nowUtc, CancellationToken ct = default);

    /// <summary>단일 서비스 정책. Catalog에 없는 ServiceCode면 null.</summary>
    Task<UsagePolicySnapshot?> ResolveAsync(Guid tenantId, string serviceCode, DateTime nowUtc, CancellationToken ct = default);

    Task<UsageServiceCatalog?> GetCatalogEntryAsync(string serviceCode, CancellationToken ct = default);
}
