using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Seed;
using Hubone.Shared.Billing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>SeedData.EnsureSeedAsync가 실제로 오류 없이 실행되고, 5단계가 메꾼 gap을 검증한다.</summary>
public class SeedDataTests
{
    [Fact]
    public async Task EnsureSeedAsync_RunsWithoutError_AndFillsBetaPlanGap()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>().UseSqlite(connection).Options;
        using var db = new ControlPlaneDbContext(options);
        db.Database.EnsureCreated();

        await SeedData.EnsureSeedAsync(db, NullLogger.Instance);

        // gap 해소: Subscription.PlanCode="beta"에 대응하는 실제 Plan row가 있어야 한다.
        Assert.True(await db.Plans.AnyAsync(p => p.PlanCode == SeedData.DemoPlanCode && p.Status == PlanStatus.Active));

        // 5단계 카탈로그/계약이 실제로 만들어졌는지 확인.
        Assert.True(await db.ProductCatalogItems.AnyAsync(p => p.ProductCode == BillingProductCodes.BaseSubscription));
        Assert.True(await db.ProductCatalogItems.AnyAsync(p => p.ProductCode == BillingProductCodes.InitialInstallation));
        Assert.Equal(11, await db.ProductCatalogItems.CountAsync());

        var contract = await db.CustomerContracts.Include(c => c.LineItems).FirstOrDefaultAsync();
        Assert.NotNull(contract);
        Assert.Equal(ContractStatus.Active, contract!.Status);
        Assert.Equal(2, contract.LineItems.Count);
        Assert.All(contract.LineItems, l => Assert.Equal(DiscountType.Percentage, l.DiscountType));

        // Invoice는 시드에서 만들지 않는다 — BillingWorker/수동 트리거가 나중에 만들어야 한다.
        Assert.False(await db.Invoices.AnyAsync());

        // entitlement 파이프라인이 이 계약을 "현재 구독"으로 인식할 수 있도록 Subscription row가 생겼는지.
        Assert.True(await db.Subscriptions.AnyAsync(s => s.PlanCode == $"contract:{contract.ContractNumber}"));

        // 두 번째 호출은 아무 것도 하지 않아야 한다(idempotent).
        await SeedData.EnsureSeedAsync(db, NullLogger.Instance);
        Assert.Equal(1, await db.Tenants.CountAsync());
    }
}
