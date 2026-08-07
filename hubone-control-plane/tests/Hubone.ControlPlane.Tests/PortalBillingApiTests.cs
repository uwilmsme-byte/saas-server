using System.Net;
using Hubone.ControlPlane.Domain;
using System.Net.Http.Json;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>요구사항 14: Portal API는 내부 할인율/원가/관리자 메모 등 운영자 전용 필드를 노출하지 않는다.</summary>
public class PortalBillingApiTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public PortalBillingApiTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    private static readonly string[] ForbiddenJsonKeys =
    {
        "rateCardId", "rateCardVersion", "sourceReferenceType", "sourceReferenceId",
        "notesInternal", "approvedByAdminId", "recordedByAdminId", "paymentTermsDays", "graceDays",
    };

    private async Task<(Guid TenantId, Guid InvoiceId)> SeedIssuedInvoiceAsync()
    {
        var start = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var period = new BillingPeriod
        {
            CustomerContractId = seeded.ContractId,
            PeriodStartUtc = start,
            PeriodEndUtc = start.AddMonths(1),
            Status = BillingPeriodStatus.Open,
        };
        db.BillingPeriods.Add(period);
        await db.SaveChangesAsync();

        var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();
        await contracts.ActivateAsync(seeded.ContractId, "test-admin");

        var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IInvoiceLifecycleService>();
        var invoice = await billing.CalculateDraftInvoiceAsync(period.Id);
        var issued = await lifecycle.IssueAsync(invoice.Id, "test-admin");

        return (seeded.TenantId, issued.Id);
    }

    [Fact]
    public async Task GetInvoice_ResponseDoesNotContainInternalFields()
    {
        var (tenantId, invoiceId) = await SeedIssuedInvoiceAsync();
        var portal = await _factory.CreatePortalClientAsync(tenantId);

        var resp = await portal.GetAsync($"api/portal/invoices/{invoiceId}");
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync();

        foreach (var key in ForbiddenJsonKeys)
        {
            Assert.DoesNotContain($"\"{key}\"", json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task GetSubscription_ResponseDoesNotContainInternalFields()
    {
        var (tenantId, _) = await SeedIssuedInvoiceAsync();
        var portal = await _factory.CreatePortalClientAsync(tenantId);

        var resp = await portal.GetAsync("api/portal/subscription");
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync();

        foreach (var key in ForbiddenJsonKeys)
        {
            Assert.DoesNotContain($"\"{key}\"", json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ListInvoices_DoesNotIncludeDraftInvoices()
    {
        // Draft/ReadyForReview 인보이스는 아직 확정 전이라 병원에 노출하지 않는다.
        var start = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            var period = new BillingPeriod { CustomerContractId = seeded.ContractId, PeriodStartUtc = start, PeriodEndUtc = start.AddMonths(1), Status = BillingPeriodStatus.Open };
            db.BillingPeriods.Add(period);
            await db.SaveChangesAsync();

            var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
            await billing.CalculateDraftInvoiceAsync(period.Id); // Draft로만 남김, Issue 안 함
        }

        var portal = await _factory.CreatePortalClientAsync(seeded.TenantId);
        var resp = await portal.GetAsync("api/portal/invoices");
        resp.EnsureSuccessStatusCode();
        var invoices = await resp.Content.ReadFromJsonAsync<List<object>>();
        Assert.Empty(invoices!);
    }
}
