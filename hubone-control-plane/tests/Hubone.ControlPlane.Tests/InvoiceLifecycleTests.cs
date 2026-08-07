using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class InvoiceLifecycleTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public InvoiceLifecycleTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    private async Task<Invoice> SeedDraftInvoiceAsync()
    {
        var start = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var period = new BillingPeriod { CustomerContractId = seeded.ContractId, PeriodStartUtc = start, PeriodEndUtc = end, Status = BillingPeriodStatus.Open };
        db.BillingPeriods.Add(period);
        await db.SaveChangesAsync();

        var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        return await billing.CalculateDraftInvoiceAsync(period.Id);
    }

    // ---- 요구사항 7: Draft만 재계산 가능 (여기서는 Issue 이후 SubmitForReview 등 다른 전이 시도로 확인) ----

    [Fact]
    public async Task SubmitForReview_OnAlreadyIssuedInvoice_Throws()
    {
        var invoice = await SeedDraftInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();

        await lifecycle.IssueAsync(invoice.Id, "test-admin");

        await Assert.ThrowsAsync<BillingConflictException>(() => lifecycle.SubmitForReviewAsync(invoice.Id, "test-admin"));
    }

    // ---- 요구사항 8: Issued 이후 금액 직접수정 불가 — adjustment로만 반영 ----

    [Fact]
    public async Task Issue_ThenAddCreditAdjustment_LineItemsUnchanged_OutstandingReduced()
    {
        var invoice = await SeedDraftInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        await lifecycle.IssueAsync(invoice.Id, "test-admin");
        var beforeLineCount = await db.InvoiceLineItems.CountAsync(l => l.InvoiceId == invoice.Id);
        var beforeAmounts = await db.InvoiceLineItems.Where(l => l.InvoiceId == invoice.Id)
            .Select(l => l.LineAmountExcludingVat).ToListAsync();

        var issued = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        var creditAmount = issued.TotalAmountIncludingVat / 2m / 1.10m; // VAT 제외 절반 정도

        await lifecycle.AddAdjustmentAsync(
            issued.TenantId, invoice.Id, BillingAdjustmentType.Credit, creditAmount, 0.10m,
            reasonCode: "GOODWILL", reasonDescription: "테스트 조정", approvedByAdminId: "test-admin");

        var afterLineCount = await db.InvoiceLineItems.CountAsync(l => l.InvoiceId == invoice.Id);
        var afterAmounts = await db.InvoiceLineItems.Where(l => l.InvoiceId == invoice.Id)
            .Select(l => l.LineAmountExcludingVat).ToListAsync();
        Assert.Equal(beforeLineCount, afterLineCount);
        Assert.Equal(beforeAmounts.OrderBy(x => x), afterAmounts.OrderBy(x => x));

        var afterInvoice = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        Assert.True(afterInvoice.OutstandingAmount < issued.OutstandingAmount);
    }

    // ---- 요구사항 10: 부분납부/완납/미납 상태가 정확히 계산된다 ----

    [Fact]
    public async Task RecordPayment_Partial_SetsPartiallyPaid()
    {
        var invoice = await SeedDraftInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        await lifecycle.IssueAsync(invoice.Id, "test-admin");
        var issued = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);

        await lifecycle.RecordPaymentAsync(invoice.Id, PaymentMethod.BankTransfer, issued.TotalAmountIncludingVat / 2m,
            DateTime.UtcNow, "REF-1", "test-admin", null);

        var afterPartial = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        Assert.Equal(InvoiceStatus.PartiallyPaid, afterPartial.Status);
        Assert.True(afterPartial.OutstandingAmount > 0m);
    }

    [Fact]
    public async Task RecordPayment_FullAmount_SetsPaid()
    {
        var invoice = await SeedDraftInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        await lifecycle.IssueAsync(invoice.Id, "test-admin");
        var issued = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);

        await lifecycle.RecordPaymentAsync(invoice.Id, PaymentMethod.BankTransfer, issued.TotalAmountIncludingVat,
            DateTime.UtcNow, "REF-2", "test-admin", null);

        var afterFull = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        Assert.Equal(InvoiceStatus.Paid, afterFull.Status);
        Assert.Equal(0m, afterFull.OutstandingAmount);
    }

    [Fact]
    public async Task NoPayment_RemainsIssued_OutstandingEqualsTotal()
    {
        var invoice = await SeedDraftInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        await lifecycle.IssueAsync(invoice.Id, "test-admin");

        var unpaid = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        Assert.Equal(InvoiceStatus.Issued, unpaid.Status);
        Assert.Equal(unpaid.TotalAmountIncludingVat, unpaid.OutstandingAmount);
    }

    // ---- Void는 완납된 Invoice에서 금지 ----

    [Fact]
    public async Task Void_OnPaidInvoice_Throws()
    {
        var invoice = await SeedDraftInvoiceAsync();
        using var scope = _factory.Services.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        await lifecycle.IssueAsync(invoice.Id, "test-admin");
        var issued = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == invoice.Id);
        await lifecycle.RecordPaymentAsync(invoice.Id, PaymentMethod.Cash, issued.TotalAmountIncludingVat, DateTime.UtcNow, null, "test-admin", null);

        await Assert.ThrowsAsync<BillingConflictException>(() => lifecycle.VoidAsync(invoice.Id, "test-admin", "실수"));
    }
}
