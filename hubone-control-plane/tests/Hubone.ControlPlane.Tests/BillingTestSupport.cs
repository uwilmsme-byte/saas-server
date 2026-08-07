using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// 청구 관련 테스트들이 공유하는 셋업 헬퍼. UsageTestSupport와 동일한 이유로 매 호출마다 고유한
/// 코드를 생성해 같은 WebApplicationFactory(=같은 인메모리 DB)를 공유하는 테스트끼리 충돌하지 않게 한다.
/// Admin API(AdminContractsController 등)는 별도 컨트롤러 테스트에서 다루므로, 여기서는 서비스
/// 계층(IContractService/IBillingCalculationService/IInvoiceLifecycleService)을 직접 테스트하기
/// 위해 DbContext로 직접 시드한다.
/// </summary>
internal static class BillingTestSupport
{
    public sealed record SeededContract(
        Guid TenantId, Guid ContractId, Guid RateCardId,
        string SubscriptionProductCode, string OneTimeProductCode, string MeteredProductCode, string ServiceCode);

    public static async Task<SeededContract> SeedDraftContractAsync(
        ControlPlaneWebApplicationFactory factory,
        DateTime? startsOn = null,
        int billingAnchorDay = 1,
        BillingCycle cycle = BillingCycle.Monthly,
        int graceDays = 14,
        bool prorationEnabled = true,
        decimal subscriptionMonthlyPrice = 100_000m,
        decimal meteredIncludedQuantity = 1000m,
        decimal meteredUnitPrice = 10m,
        decimal? meteredOverageUnitPrice = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var subscriptionProductCode = $"test.sub.{suffix}";
        var oneTimeProductCode = $"test.onetime.{suffix}";
        var meteredProductCode = $"test.metered.{suffix}";
        var serviceCode = $"test.service.{suffix}";

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        var tenant = new Tenant { Name = $"Billing-Test-{suffix}", Status = TenantStatus.Active };
        db.Tenants.Add(tenant);

        db.UsageServiceCatalogs.Add(new UsageServiceCatalog
        {
            ServiceCode = serviceCode,
            DisplayName = "Test Metered Service",
            Unit = "count",
        });

        db.ProductCatalogItems.AddRange(
            new ProductCatalogItem { ProductCode = subscriptionProductCode, DisplayName = "Test Subscription", ProductType = ProductType.Recurring, BillingUnit = Domain.BillingUnit.Month },
            new ProductCatalogItem { ProductCode = oneTimeProductCode, DisplayName = "Test Install Fee", ProductType = ProductType.OneTime, BillingUnit = Domain.BillingUnit.Each },
            new ProductCatalogItem { ProductCode = meteredProductCode, DisplayName = "Test Metered Product", ProductType = ProductType.Metered, BillingUnit = Domain.BillingUnit.Messages, ServiceCode = serviceCode });

        var rateCard = new RateCard { Version = $"test-{suffix}", Status = RateCardStatus.Active, EffectiveFromUtc = DateTime.UtcNow.AddDays(-1) };
        rateCard.Items.Add(new RateCardItem { RateCardId = rateCard.Id, ProductCode = subscriptionProductCode, UnitPriceExcludingVat = subscriptionMonthlyPrice, VatRate = 0.10m, BillingUnit = Domain.BillingUnit.Month, RoundingRule = "RoundUp" });
        rateCard.Items.Add(new RateCardItem { RateCardId = rateCard.Id, ProductCode = oneTimeProductCode, UnitPriceExcludingVat = 500_000m, VatRate = 0.10m, BillingUnit = Domain.BillingUnit.Each, RoundingRule = "RoundUp" });
        rateCard.Items.Add(new RateCardItem
        {
            RateCardId = rateCard.Id,
            ServiceCode = serviceCode,
            UnitPriceExcludingVat = meteredUnitPrice,
            OverageUnitPriceExcludingVat = meteredOverageUnitPrice,
            VatRate = 0.10m,
            BillingUnit = Domain.BillingUnit.Messages,
            IncludedQuantity = meteredIncludedQuantity,
            RoundingRule = "RoundUp",
        });
        db.RateCards.Add(rateCard);

        var contractStart = startsOn ?? DateTime.UtcNow.AddDays(-1);
        var contract = new CustomerContract
        {
            TenantId = tenant.Id,
            ContractNumber = $"CTR-TEST-{suffix}",
            Status = ContractStatus.Draft,
            StartsOn = contractStart,
            BillingCycle = cycle,
            BillingAnchorDay = billingAnchorDay,
            RateCardId = rateCard.Id,
            PaymentTermsDays = 15,
            GraceDays = graceDays,
            ProrationEnabled = prorationEnabled,
        };
        contract.LineItems.Add(new ContractLineItem
        {
            CustomerContractId = contract.Id,
            ProductCode = subscriptionProductCode,
            Quantity = 1m,
            BillingType = ContractLineBillingType.Recurring,
            StartsOn = contractStart,
        });
        contract.LineItems.Add(new ContractLineItem
        {
            CustomerContractId = contract.Id,
            ProductCode = oneTimeProductCode,
            Quantity = 1m,
            BillingType = ContractLineBillingType.OneTime,
            StartsOn = contractStart,
        });
        contract.LineItems.Add(new ContractLineItem
        {
            CustomerContractId = contract.Id,
            ProductCode = meteredProductCode,
            Quantity = 1m,
            BillingType = ContractLineBillingType.Metered,
            StartsOn = contractStart,
        });
        db.CustomerContracts.Add(contract);

        await db.SaveChangesAsync();

        return new SeededContract(tenant.Id, contract.Id, rateCard.Id, subscriptionProductCode, oneTimeProductCode, meteredProductCode, serviceCode);
    }

    public static async Task AddUsageEventAsync(
        ControlPlaneWebApplicationFactory factory, Guid tenantId, string serviceCode, decimal quantity, DateTime occurredAtUtc,
        UsageEventStatus status = UsageEventStatus.Accepted)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        db.UsageEvents.Add(new UsageEvent
        {
            EventId = Guid.NewGuid(),
            TenantId = tenantId,
            ServiceCode = serviceCode,
            OccurredAtUtc = occurredAtUtc,
            ReceivedAtUtc = DateTime.UtcNow,
            Quantity = quantity,
            Unit = "count",
            Status = status,
            Source = UsageEventSource.ManualAdjustment,
        });
        await db.SaveChangesAsync();
    }

    public static async Task<T> WithScopedServiceAsync<T>(ControlPlaneWebApplicationFactory factory, Func<IServiceProvider, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    public static async Task<Invoice?> FindInvoiceByPeriodAsync(ControlPlaneWebApplicationFactory factory, Guid billingPeriodId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        return await db.Invoices.Include(i => i.LineItems).AsNoTracking()
            .Where(i => i.BillingPeriodId == billingPeriodId && i.Status != InvoiceStatus.Voided)
            .FirstOrDefaultAsync();
    }
}
