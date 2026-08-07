using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>요구사항 9: manual adjustment와 void는 AuditLog에 기록되어야 한다.</summary>
public class BillingAdjustmentAuditTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public BillingAdjustmentAuditTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    private async Task<Invoice> SeedIssuedInvoiceAsync()
    {
        var start = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc);
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var period = new BillingPeriod { CustomerContractId = seeded.ContractId, PeriodStartUtc = start, PeriodEndUtc = end, Status = BillingPeriodStatus.Open };
        db.BillingPeriods.Add(period);
        await db.SaveChangesAsync();

        var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var invoice = await billing.CalculateDraftInvoiceAsync(period.Id);
        return await lifecycle.IssueAsync(invoice.Id, "test-admin");
    }

    [Fact]
    public async Task AddAdjustment_WritesAuditLog()
    {
        var invoice = await SeedIssuedInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        var adjustment = await lifecycle.AddAdjustmentAsync(
            invoice.TenantId, invoice.Id, BillingAdjustmentType.Waiver, 10_000m, 0.10m,
            reasonCode: "BETA_COURTESY", reasonDescription: "베타 기간 감면", approvedByAdminId: "test-admin");

        var logged = await db.AuditLogs.AnyAsync(l =>
            l.Action == AuditActions.AdjustmentCreated && l.TargetId == adjustment.Id.ToString());
        Assert.True(logged);
    }

    [Fact]
    public async Task Void_WritesAuditLog()
    {
        var invoice = await SeedIssuedInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        await lifecycle.VoidAsync(invoice.Id, "test-admin", "테스트 취소");

        var logged = await db.AuditLogs.AnyAsync(l =>
            l.Action == AuditActions.InvoiceVoided && l.TargetId == invoice.Id.ToString());
        Assert.True(logged);
    }

    [Fact]
    public async Task Void_ReopensBillingPeriod_ForReissue()
    {
        var invoice = await SeedIssuedInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        await lifecycle.VoidAsync(invoice.Id, "test-admin", "재발행 필요");

        var period = await db.BillingPeriods.AsNoTracking().FirstAsync(p => p.Id == invoice.BillingPeriodId);
        Assert.Equal(BillingPeriodStatus.Draft, period.Status);

        // 재계산 및 새 invoice 생성이 가능해야 한다 — voided invoice와는 별개의 새 InvoiceNumber.
        var newInvoice = await billing.CalculateDraftInvoiceAsync(period.Id);
        Assert.NotEqual(invoice.InvoiceNumber, newInvoice.InvoiceNumber);
    }
}
