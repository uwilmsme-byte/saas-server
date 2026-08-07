using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Options;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hubone.ControlPlane.Api.Workers;

/// <summary>
/// 5단계 주기 작업: (1) Active 계약의 끝난 청구 주기를 찾아 BillingPeriod + Draft Invoice를 자동 생성,
/// (2) 기한이 지난 Invoice를 Overdue로 라벨링(entitlement에는 영향 없음), (3) grace 임박/도달을
/// BillingAlert로만 통지한다. <b>이 워커는 FeatureEntitlement/Subscription을 절대 직접 건드리지
/// 않는다</b> — 미납으로 인한 구독 기능 제한은 운영자가 IContractService.RestrictSubscriptionFeaturesAsync를
/// 통해 명시적으로 실행해야만 반영된다(스펙: "단순 연체로 자동 기능 차단 금지").
/// </summary>
public sealed class BillingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ControlPlaneOptions _options;
    private readonly ILogger<BillingWorker> _logger;

    public BillingWorker(IServiceScopeFactory scopeFactory, IOptions<ControlPlaneOptions> options, ILogger<BillingWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromHours(Math.Max(1, _options.BillingWorkerIntervalHours));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Billing cycle failed unexpectedly.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        using (var scope = _scopeFactory.CreateScope())
        {
            var billing = scope.ServiceProvider.GetRequiredService<IBillingCalculationService>();
            var generated = await billing.GeneratePeriodsAsync(contractId: null, now, ct);
            if (generated.Count > 0)
            {
                _logger.LogInformation("Billing worker generated {Count} new billing period(s).", generated.Count);
            }
        }

        using (var scope = _scopeFactory.CreateScope())
        {
            await MarkOverdueInvoicesAsync(scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>(), now, ct);
        }

        using (var scope = _scopeFactory.CreateScope())
        {
            await RaiseGraceAlertsAsync(
                scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>(),
                scope.ServiceProvider.GetRequiredService<IBillingAlertService>(),
                now, ct);
        }
    }

    private static async Task MarkOverdueInvoicesAsync(ControlPlaneDbContext db, DateTime now, CancellationToken ct)
    {
        var overdue = await db.Invoices
            .Where(i => (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartiallyPaid) && i.DueDate < now)
            .ToListAsync(ct);

        foreach (var invoice in overdue)
        {
            invoice.Status = InvoiceStatus.Overdue;
            invoice.UpdatedAtUtc = now;
        }

        if (overdue.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task RaiseGraceAlertsAsync(ControlPlaneDbContext db, IBillingAlertService alerts, DateTime now, CancellationToken ct)
    {
        var overdueInvoices = await db.Invoices
            .Where(i => i.Status == InvoiceStatus.Overdue)
            .ToListAsync(ct);
        if (overdueInvoices.Count == 0)
        {
            return;
        }

        var contractIds = overdueInvoices.Select(i => i.CustomerContractId).Distinct().ToList();
        var contracts = await db.CustomerContracts
            .Where(c => contractIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var leadTime = TimeSpan.FromDays(Math.Max(0, _options.BillingGraceAlertLeadDays));

        foreach (var invoice in overdueInvoices)
        {
            if (!contracts.TryGetValue(invoice.CustomerContractId, out var contract))
            {
                continue;
            }

            var graceEndsAtUtc = invoice.DueDate.AddDays(contract.GraceDays);

            if (now >= graceEndsAtUtc)
            {
                await alerts.RaiseAsync(
                    BillingAlertType.ContractGracePeriodEnded, BillingAlertSeverity.Critical,
                    invoice.TenantId, contract.Id, invoice.Id, dedupeKey: invoice.Id.ToString(),
                    message: $"{contract.ContractNumber} 계약의 청구서({invoice.InvoiceNumber}) grace 기간이 종료되었습니다. " +
                        "운영자가 구독 기능 제한 여부를 검토해야 합니다.",
                    ct: ct);
            }
            else if (now >= graceEndsAtUtc - leadTime)
            {
                await alerts.RaiseAsync(
                    BillingAlertType.ContractGracePeriodEnding, BillingAlertSeverity.Warning,
                    invoice.TenantId, contract.Id, invoice.Id, dedupeKey: invoice.Id.ToString(),
                    message: $"{contract.ContractNumber} 계약의 청구서({invoice.InvoiceNumber}) grace 기간이 " +
                        $"{graceEndsAtUtc:yyyy-MM-dd}에 종료됩니다.",
                    ct: ct);
            }
        }
    }
}
