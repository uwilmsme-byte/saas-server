using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// BillingWorker가 매 tick마다 호출하는 핵심 로직(IBillingCalculationService.GeneratePeriodsAsync)의
/// 월경계/timezone 관련 동작을 검증한다 — 요구사항 16. BackgroundService 자체(ExecuteAsync 루프)는
/// 다른 워커들과 같은 이유로 직접 단위테스트하지 않고, 그 워커가 매 tick 호출하는 서비스 메서드를
/// 테스트한다(BundleCleanupWorker 등 기존 패턴과 동일).
/// </summary>
public class BillingWorkerPeriodGenerationTests : IClassFixture<ControlPlaneWebApplicationFactory>
{
    private readonly ControlPlaneWebApplicationFactory _factory;

    public BillingWorkerPeriodGenerationTests(ControlPlaneWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task GeneratePeriods_AnchorDay31_ShortMonthsDoNotSkipOrDuplicate()
    {
        // anchor=31, 1/31 시작 → 1월, 2월(28일 보정), 3월(31일) 순서로 겹침/누락 없이 생성돼야 한다.
        var start = new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc);
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start, billingAnchorDay: 31);

        using (var scope = _factory.Services.CreateScope())
        {
            var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();
            await contracts.ActivateAsync(seeded.ContractId, "test-admin");
        }

        // 1/31, 2/28(짧은 달 보정), 3/31(다음 달엔 anchor=31로 복귀), 이 세 주기가 전부 끝나는 시점.
        var nowUtc = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        using var scope2 = _factory.Services.CreateScope();
        var billing = scope2.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var generated = await billing.GeneratePeriodsAsync(seeded.ContractId, nowUtc);

        var starts = generated.Select(p => p.PeriodStartUtc).OrderBy(d => d).ToList();
        Assert.Equal(3, starts.Count);
        Assert.Equal(new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc), starts[0]);
        Assert.Equal(new DateTime(2026, 2, 28, 0, 0, 0, DateTimeKind.Utc), starts[1]); // 평년 2월
        Assert.Equal(new DateTime(2026, 3, 31, 0, 0, 0, DateTimeKind.Utc), starts[2]); // 3월엔 anchor=31로 복귀

        // 인접한 두 기간이 겹치거나 사이가 비면 안 된다: 이전 기간의 End == 다음 기간의 Start.
        var ordered = generated.OrderBy(p => p.PeriodStartUtc).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            Assert.Equal(ordered[i - 1].PeriodEndUtc, ordered[i].PeriodStartUtc);
        }
    }

    [Fact]
    public async Task GeneratePeriods_QuarterlyCycle_GeneratesThreeMonthPeriods()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start, billingAnchorDay: 1, cycle: BillingCycle.Quarterly);

        using (var scope = _factory.Services.CreateScope())
        {
            var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();
            await contracts.ActivateAsync(seeded.ContractId, "test-admin");
        }

        var nowUtc = new DateTime(2026, 6, 15, 0, 0, 0, DateTimeKind.Utc); // Q1(1~3월)만 완전히 끝난 시점, Q2(4~6월)는 아직 진행 중
        using var scope2 = _factory.Services.CreateScope();
        var billing = scope2.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var generated = await billing.GeneratePeriodsAsync(seeded.ContractId, nowUtc);

        var period = Assert.Single(generated);
        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), period.PeriodStartUtc);
        Assert.Equal(new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc), period.PeriodEndUtc);
    }

    [Fact]
    public async Task GeneratePeriods_ContractEndsMidCycle_DoesNotGeneratePeriodsAfterEnd()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var contractEndsOn = new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc);
        var seeded = await BillingTestSupport.SeedDraftContractAsync(_factory, startsOn: start, billingAnchorDay: 1);

        using (var scope = _factory.Services.CreateScope())
        {
            var contracts = scope.ServiceProvider.GetRequiredService<IContractService>();
            var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            await contracts.ActivateAsync(seeded.ContractId, "test-admin");

            var contract = await db.CustomerContracts.FirstAsync(c => c.Id == seeded.ContractId);
            contract.EndsOn = contractEndsOn;
            await db.SaveChangesAsync();
        }

        var nowUtc = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        using var scope2 = _factory.Services.CreateScope();
        var billing = scope2.ServiceProvider.GetRequiredService<IBillingCalculationService>();
        var generated = await billing.GeneratePeriodsAsync(seeded.ContractId, nowUtc);

        // 계약이 2월 중순에 끝나므로, 2월 주기가 시작하기 전(2/1 < 2/15)까지만 생성되고 그 이후로는
        // 무한정 계속 생성되지 않아야 한다 — 3월 이후 주기가 하나도 없는지가 이 테스트의 핵심.
        Assert.All(generated, p => Assert.True(p.PeriodStartUtc < contractEndsOn));
        Assert.DoesNotContain(generated, p => p.PeriodStartUtc >= new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
    }
}
