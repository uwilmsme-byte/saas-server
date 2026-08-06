using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Usage;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Usage;

public sealed class UsagePolicyResolver : IUsagePolicyResolver
{
    private readonly ControlPlaneDbContext _db;

    public UsagePolicyResolver(ControlPlaneDbContext db) => _db = db;

    public Task<UsageServiceCatalog?> GetCatalogEntryAsync(string serviceCode, CancellationToken ct = default)
        => _db.UsageServiceCatalogs.AsNoTracking().FirstOrDefaultAsync(c => c.ServiceCode == serviceCode, ct);

    public async Task<UsagePolicySnapshot?> ResolveAsync(Guid tenantId, string serviceCode, DateTime nowUtc, CancellationToken ct = default)
    {
        var all = await ResolveAllAsync(tenantId, nowUtc, ct);
        return all.FirstOrDefault(s => s.ServiceCode == serviceCode);
    }

    public async Task<IReadOnlyList<UsagePolicySnapshot>> ResolveAllAsync(Guid tenantId, DateTime nowUtc, CancellationToken ct = default)
    {
        var catalog = await _db.UsageServiceCatalogs.AsNoTracking().ToListAsync(ct);

        var planCode = await _db.Subscriptions.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .OrderByDescending(s => s.CreatedAtUtc)
            .Select(s => s.PlanCode)
            .FirstOrDefaultAsync(ct);

        var planAllowances = planCode is null
            ? new List<UsagePlanAllowance>()
            : await _db.UsagePlanAllowances.AsNoTracking().Where(p => p.PlanCode == planCode).ToListAsync(ct);
        var planByService = planAllowances.ToDictionary(p => p.ServiceCode);

        var overrides = await _db.TenantUsagePolicies.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsEnabled
                && p.EffectiveFromUtc <= nowUtc
                && (p.EffectiveToUtc == null || p.EffectiveToUtc >= nowUtc))
            .ToListAsync(ct);
        var overrideByService = overrides.ToDictionary(o => o.ServiceCode);

        // "Enabled but with no override row" 와 "명시적으로 IsEnabled=false" 를 구분하기 위해
        // 비활성 override(만료되지 않은 disabled row)도 별도로 조회한다.
        var explicitlyDisabled = await _db.TenantUsagePolicies.AsNoTracking()
            .Where(p => p.TenantId == tenantId && !p.IsEnabled)
            .Select(p => p.ServiceCode)
            .ToListAsync(ct);
        var disabledSet = explicitlyDisabled.ToHashSet();

        var result = new List<UsagePolicySnapshot>();
        foreach (var catalogEntry in catalog)
        {
            planByService.TryGetValue(catalogEntry.ServiceCode, out var plan);
            overrideByService.TryGetValue(catalogEntry.ServiceCode, out var over);

            var snapshot = new UsagePolicySnapshot
            {
                ServiceCode = catalogEntry.ServiceCode,
                Unit = catalogEntry.Unit,
                IsEnabled = catalogEntry.DefaultEnabled && !disabledSet.Contains(catalogEntry.ServiceCode),
                IncludedQuantity = over?.IncludedQuantityOverride ?? plan?.IncludedQuantity ?? 0,
                HardLimitQuantity = over?.HardLimitQuantityOverride ?? plan?.HardLimitQuantity,
                OverageAllowed = over?.OverageAllowedOverride ?? plan?.OverageAllowed ?? false,
                OfflineEmergencyAllowance = over?.OfflineEmergencyAllowanceOverride ?? plan?.OfflineEmergencyAllowance ?? 0,
                SupportsOfflineAllowance = catalogEntry.SupportsOfflineAllowance,
                AlertThresholdPercents = over?.GetAlertThresholdPercents() ?? new[] { 50, 80, 100 },
                RequiredFeatureCode = catalogEntry.RequiredFeatureCode,
            };
            result.Add(snapshot);
        }

        return result;
    }
}
