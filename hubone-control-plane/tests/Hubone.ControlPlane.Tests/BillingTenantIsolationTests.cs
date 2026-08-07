using System.Net;
using Hubone.ControlPlane.Domain;
using System.Net.Http.Json;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>요구사항 13: Tenant A는 Tenant B의 계약, Invoice, 청구 정보를 조회할 수 없다.</summary>
public class BillingTenantIsolationTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public BillingTenantIsolationTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    private async Task<(Guid TenantId, Guid InvoiceId)> SeedIssuedInvoiceAsync(DateTime start)
    {
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var period = new BillingPeriod { CustomerContractId = seeded.ContractId, PeriodStartUtc = start, PeriodEndUtc = start.AddMonths(1), Status = BillingPeriodStatus.Open };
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
    public async Task PortalInvoice_OtherTenantId_ReturnsNotFound()
    {
        var tenantA = await SeedIssuedInvoiceAsync(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        var tenantB = await SeedIssuedInvoiceAsync(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));

        var portalA = await _factory.CreatePortalClientAsync(tenantA.TenantId);

        // Tenant A의 유효한 키로 Tenant B의 invoiceId를 조회 시도 — 존재 여부조차 알 수 없어야 한다(404).
        var resp = await portalA.GetAsync($"api/portal/invoices/{tenantB.InvoiceId}");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task PortalInvoiceList_OnlyReturnsOwnTenantInvoices()
    {
        var tenantA = await SeedIssuedInvoiceAsync(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var tenantB = await SeedIssuedInvoiceAsync(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        var portalA = await _factory.CreatePortalClientAsync(tenantA.TenantId);
        var resp = await portalA.GetAsync("api/portal/invoices");
        resp.EnsureSuccessStatusCode();

        var json = await resp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(tenantB.InvoiceId.ToString(), json);
    }

    [Fact]
    public async Task AdminInvoicesFilteredByTenant_DoesNotLeakOtherTenant()
    {
        var tenantA = await SeedIssuedInvoiceAsync(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var tenantB = await SeedIssuedInvoiceAsync(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var admin = _factory.CreateAdminClient();
        var resp = await admin.GetAsync($"api/admin/invoices?tenantId={tenantA.TenantId}");
        resp.EnsureSuccessStatusCode();

        var json = await resp.Content.ReadAsStringAsync();
        Assert.Contains(tenantA.InvoiceId.ToString(), json);
        Assert.DoesNotContain(tenantB.InvoiceId.ToString(), json);
    }
}
