using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class BillingCalculationServiceTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public BillingCalculationServiceTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    private async Task<(BillingTestSupport.SeededContract Seeded, BillingPeriod Period)> SeedOpenPeriodAsync(
        DateTime periodStart, DateTime periodEnd,
        decimal meteredIncludedQuantity = 1000m, decimal meteredUnitPrice = 10m, decimal? meteredOverageUnitPrice = null)
    {
        var seeded = await BillingTestSupport.SeedDraftContractAsync(
            _factory, startsOn: periodStart, meteredIncludedQuantity: meteredIncludedQuantity,
            meteredUnitPrice: meteredUnitPrice, meteredOverageUnitPrice: meteredOverageUnitPrice);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var period = new BillingPeriod
        {
            CustomerContractId = seeded.ContractId,
            PeriodStartUtc = periodStart,
            PeriodEndUtc = periodEnd,
            Status = BillingPeriodStatus.Open,
        };
        db.BillingPeriods.Add(period);
        await db.SaveChangesAsync();

        return (seeded, period);
    }

    // ---- 요구사항 2: line item 유형별 정확한 생성 ----

    [Fact]
    public async Task Calculate_CreatesSubscriptionAndOneTimeLines()
    {
        var start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var (seeded, period) = await SeedOpenPeriodAsync(start, end);

        using var scope = _factory.Services.CreateScope();
        var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var invoice = await billing.CalculateDraftInvoiceAsync(period.Id);

        Assert.Contains(invoice.LineItems, l => l.LineType == InvoiceLineType.Subscription && l.ProductCode == seeded.SubscriptionProductCode);
        Assert.Contains(invoice.LineItems, l => l.LineType == InvoiceLineType.OneTime && l.ProductCode == seeded.OneTimeProductCode);
    }

    [Fact]
    public async Task Calculate_OneTimeLine_NotRepeatedInNextPeriod()
    {
        var start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var (seeded, period) = await SeedOpenPeriodAsync(start, end);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        await billing.CalculateDraftInvoiceAsync(period.Id);

        var secondPeriod = new BillingPeriod
        {
            CustomerContractId = seeded.ContractId,
            PeriodStartUtc = end,
            PeriodEndUtc = end.AddMonths(1),
            Status = BillingPeriodStatus.Open,
        };
        db.BillingPeriods.Add(secondPeriod);
        await db.SaveChangesAsync();

        var secondInvoice = await billing.CalculateDraftInvoiceAsync(secondPeriod.Id);
        Assert.DoesNotContain(secondInvoice.LineItems, l => l.LineType == InvoiceLineType.OneTime);
    }

    // ---- 요구사항 5: 실패/취소/중복 UsageEvent는 청구되지 않는다 ----

    [Fact]
    public async Task Calculate_OnlyCountsAcceptedUsageEvents_WithinPeriod()
    {
        var start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var (seeded, period) = await SeedOpenPeriodAsync(start, end, meteredIncludedQuantity: 0m, meteredUnitPrice: 10m);

        // Accepted, 기간 내부 — 청구 대상
        await BillingTestSupport.AddUsageEventAsync(_factory, seeded.TenantId, seeded.ServiceCode, 100m, start.AddDays(5), UsageEventStatus.Accepted);
        // Rejected/Cancelled/Pending — 청구 제외
        await BillingTestSupport.AddUsageEventAsync(_factory, seeded.TenantId, seeded.ServiceCode, 999m, start.AddDays(6), UsageEventStatus.Rejected);
        await BillingTestSupport.AddUsageEventAsync(_factory, seeded.TenantId, seeded.ServiceCode, 999m, start.AddDays(7), UsageEventStatus.Cancelled);
        await BillingTestSupport.AddUsageEventAsync(_factory, seeded.TenantId, seeded.ServiceCode, 999m, start.AddDays(8), UsageEventStatus.Pending);
        // 기간 밖(다음 달) — 청구 제외
        await BillingTestSupport.AddUsageEventAsync(_factory, seeded.TenantId, seeded.ServiceCode, 999m, end.AddDays(1), UsageEventStatus.Accepted);

        using var scope = _factory.Services.CreateScope();
        var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var invoice = await billing.CalculateDraftInvoiceAsync(period.Id);

        var usageLine = Assert.Single(invoice.LineItems, l => l.LineType == InvoiceLineType.Usage);
        Assert.Equal(100m, usageLine.Quantity); // 999짜리 3건 + 기간 밖 1건은 전부 제외되어야 100만 남는다
        Assert.Equal(1000m, usageLine.LineAmountExcludingVat); // 100 * 10
    }

    // ---- 요구사항 6: RateCard 버전이 바뀌어도 이미 Issued된 Invoice 금액은 불변 ----

    [Fact]
    public async Task Issue_ThenChangeRateCardPrice_InvoiceAmountUnchanged()
    {
        var start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var (seeded, period) = await SeedOpenPeriodAsync(start, end);

        Guid invoiceId;
        decimal originalTotal;
        using (var scope = _factory.Services.CreateScope())
        {
            var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
            var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
            var invoice = await billing.CalculateDraftInvoiceAsync(period.Id);
            invoiceId = invoice.Id;
            originalTotal = invoice.TotalAmountIncludingVat;
            await lifecycle.IssueAsync(invoiceId, "test-admin");
        }

        // 가격표를 크게 바꿔본다 — 이미 발행된 Invoice/InvoiceLineItem은 스냅샷이라 영향받지 않아야 한다.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            var rateCard = await db.RateCards.Include(r => r.Items).FirstAsync(r => r.Id == seeded.RateCardId);
            foreach (var item in rateCard.Items)
            {
                item.UnitPriceExcludingVat *= 100m;
            }
            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            var reloaded = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
            Assert.Equal(originalTotal, reloaded.TotalAmountIncludingVat);
        }
    }

    // ---- 요구사항 18: beta 무료/할인 override 정확 반영 ----

    [Fact]
    public async Task Calculate_FullPercentageDiscountOverride_ZerosOutNetAmount()
    {
        var start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var (seeded, period) = await SeedOpenPeriodAsync(start, end);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            var line = await db.ContractLineItems.FirstAsync(l => l.CustomerContractId == seeded.ContractId && l.ProductCode == seeded.SubscriptionProductCode);
            line.DiscountType = DiscountType.Percentage;
            line.DiscountValue = 100m;
            await db.SaveChangesAsync();
        }

        using var verifyScope = _factory.Services.CreateScope();
        var billing = verifyScope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var invoice = await billing.CalculateDraftInvoiceAsync(period.Id);

        var subscriptionLine = invoice.LineItems.First(l => l.LineType == InvoiceLineType.Subscription);
        var discountLine = Assert.Single(invoice.LineItems, l => l.LineType == InvoiceLineType.Discount && l.ProductCode == seeded.SubscriptionProductCode);

        Assert.Equal(-subscriptionLine.LineAmountExcludingVat, discountLine.LineAmountExcludingVat);
        Assert.Equal(0m, subscriptionLine.LineAmountExcludingVat + discountLine.LineAmountExcludingVat);
    }

    // ---- Draft만 재계산 가능 ----

    [Fact]
    public async Task Recalculate_OnFinalizedPeriod_Throws()
    {
        var start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var (_, period) = await SeedOpenPeriodAsync(start, end);

        using var scope = _factory.Services.CreateScope();
        var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();

        var invoice = await billing.CalculateDraftInvoiceAsync(period.Id);
        await lifecycle.IssueAsync(invoice.Id, "test-admin");

        await Assert.ThrowsAsync<BillingConflictException>(() => billing.CalculateDraftInvoiceAsync(period.Id));
    }
}
