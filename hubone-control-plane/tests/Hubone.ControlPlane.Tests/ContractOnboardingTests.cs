using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

public class ContractOnboardingTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public ContractOnboardingTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Activate_CreatesSubscriptionRow_AndSetsContractActive()
    {
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory);

        using var scope = _factory.Services.CreateScope();
        var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        var contract = await contracts.ActivateAsync(seeded.ContractId, "test-admin");
        Assert.Equal(ContractStatus.Active, contract.Status);

        var subscription = await db.Subscriptions
            .Where(s => s.TenantId == seeded.TenantId)
            .OrderByDescending(s => s.CreatedAtUtc)
            .FirstOrDefaultAsync();
        Assert.NotNull(subscription);
        Assert.Equal($"contract:{contract.ContractNumber}", subscription!.PlanCode);
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
    }

    [Fact]
    public async Task Activate_NonDraftContract_Throws()
    {
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory);
        using var scope = _factory.Services.CreateScope();
        var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();

        await contracts.ActivateAsync(seeded.ContractId, "test-admin");

        await Assert.ThrowsAsync<BillingConflictException>(() => contracts.ActivateAsync(seeded.ContractId, "test-admin"));
    }

    // ---- 요구사항 1: 동일 계약·동일 기간 Invoice 중복 생성 금지 ----

    [Fact]
    public async Task GeneratePeriods_CalledTwice_DoesNotDuplicatePeriodsOrInvoices()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start, billingAnchorDay: 1);

        using (var scope = _factory.Services.CreateScope())
        {
            var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();
            await contracts.ActivateAsync(seeded.ContractId, "test-admin");
        }

        var farFuture = new DateTime(2026, 3, 15, 0, 0, 0, DateTimeKind.Utc); // 1월, 2월 두 주기가 이미 끝난 시점

        async Task<List<BillingPeriod>> RunOnceAsync()
        {
            using var scope = _factory.Services.CreateScope();
            var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
            return await billing.GeneratePeriodsAsync(seeded.ContractId, farFuture);
        }

        var firstRun = await RunOnceAsync();
        Assert.Equal(2, firstRun.Count); // 1월, 2월 주기

        var secondRun = await RunOnceAsync();
        Assert.Empty(secondRun); // 이미 만들어졌으므로 새로 생성되지 않음

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
        var periodCount = await db.BillingPeriods.CountAsync(p => p.CustomerContractId == seeded.ContractId);
        Assert.Equal(2, periodCount);

        var invoiceCount = await db.Invoices.CountAsync(i => i.CustomerContractId == seeded.ContractId);
        Assert.Equal(2, invoiceCount); // 기간마다 Draft invoice 1개씩만
    }
}
