using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.Shared.Billing;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

public sealed class BillingCalculationService : IBillingCalculationService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public BillingCalculationService(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    private static BillingCycleKind ToCycleKind(BillingCycle cycle) => cycle switch
    {
        BillingCycle.Quarterly => BillingCycleKind.Quarterly,
        BillingCycle.Yearly => BillingCycleKind.Yearly,
        _ => BillingCycleKind.Monthly,
    };

    private static DiscountKind ToDiscountKind(DiscountType type) => type switch
    {
        DiscountType.FixedAmount => DiscountKind.FixedAmount,
        DiscountType.Percentage => DiscountKind.Percentage,
        _ => DiscountKind.None,
    };

    public async Task<List<BillingPeriod>> GeneratePeriodsAsync(Guid? contractId, DateTime nowUtc, CancellationToken ct = default)
    {
        var query = _db.CustomerContracts.Where(c => c.Status == ContractStatus.Active);
        if (contractId.HasValue)
        {
            query = query.Where(c => c.Id == contractId.Value);
        }
        var contracts = await query.ToListAsync(ct);

        var created = new List<BillingPeriod>();
        foreach (var contract in contracts)
        {
            var cycle = ToCycleKind(contract.BillingCycle);
            var latestPeriod = await _db.BillingPeriods
                .Where(p => p.CustomerContractId == contract.Id)
                .OrderByDescending(p => p.PeriodStartUtc)
                .FirstOrDefaultAsync(ct);

            var candidateStart = latestPeriod is null
                ? BillingCalculationEngine.AnchoredPeriodStart(contract.StartsOn, contract.BillingAnchorDay, cycle)
                : BillingCalculationEngine.NextPeriodStart(latestPeriod.PeriodStartUtc, contract.BillingAnchorDay, cycle);

            // 밀린 주기가 여러 개면 한 번의 호출에서 순차적으로 전부 만든다.
            while (true)
            {
                var candidateEnd = BillingCalculationEngine.NextPeriodStart(candidateStart, contract.BillingAnchorDay, cycle);

                if (nowUtc < candidateEnd)
                {
                    break; // 아직 끝나지 않은 진행 중인 주기 — 아직 만들지 않는다.
                }
                if (contract.EndsOn.HasValue && candidateStart >= contract.EndsOn.Value)
                {
                    break; // 계약이 이 주기가 시작하기 전에 이미 종료됨.
                }

                var alreadyExists = await _db.BillingPeriods.AnyAsync(
                    p => p.CustomerContractId == contract.Id && p.PeriodStartUtc == candidateStart, ct);
                if (!alreadyExists)
                {
                    var period = new BillingPeriod
                    {
                        CustomerContractId = contract.Id,
                        PeriodStartUtc = candidateStart,
                        PeriodEndUtc = candidateEnd,
                        Status = BillingPeriodStatus.Open,
                    };
                    _db.BillingPeriods.Add(period);
                    await _db.SaveChangesAsync(ct);

                    await _auditLog.LogAsync(ActorType.System, "billing-worker", AuditActions.BillingPeriodGenerated,
                        "BillingPeriod", period.Id.ToString(), tenantId: contract.TenantId,
                        metadata: new { contract.ContractNumber, period.PeriodStartUtc, period.PeriodEndUtc }, ct: ct);

                    await CalculateDraftInvoiceAsync(period.Id, ct);
                    created.Add(period);
                }

                candidateStart = candidateEnd;
            }
        }

        return created;
    }

    public async Task<Invoice> CalculateDraftInvoiceAsync(Guid billingPeriodId, CancellationToken ct = default)
    {
        var period = await _db.BillingPeriods.FirstOrDefaultAsync(p => p.Id == billingPeriodId, ct)
            ?? throw new BillingNotFoundException("BillingPeriod not found.");

        if (period.Status is not (BillingPeriodStatus.Open or BillingPeriodStatus.Draft))
        {
            throw new BillingConflictException("CANNOT_RECALCULATE", "Draft 상태의 청구 주기만 (재)계산할 수 있습니다.");
        }

        var contract = await _db.CustomerContracts.FirstOrDefaultAsync(c => c.Id == period.CustomerContractId, ct)
            ?? throw new BillingNotFoundException("CustomerContract not found.");

        var rateCard = await _db.RateCards.Include(r => r.Items)
            .FirstOrDefaultAsync(r => r.Id == contract.RateCardId, ct)
            ?? throw new BillingConflictException("RATE_CARD_NOT_FOUND", "계약에 연결된 가격표를 찾을 수 없습니다.");

        period.Status = BillingPeriodStatus.Calculating;
        await _db.SaveChangesAsync(ct);

        var lineItems = await BuildLineItemsAsync(contract, new BillingPeriodRange(period.PeriodStartUtc, period.PeriodEndUtc), rateCard, ct);

        var existingInvoice = await _db.Invoices.Include(i => i.LineItems)
            .Where(i => i.BillingPeriodId == period.Id && i.Status != InvoiceStatus.Voided)
            .FirstOrDefaultAsync(ct);

        var isNew = existingInvoice is null;
        var invoice = existingInvoice ?? new Invoice
        {
            InvoiceNumber = await GenerateInvoiceNumberAsync(contract, period, ct),
            TenantId = contract.TenantId,
            CustomerContractId = contract.Id,
            BillingPeriodId = period.Id,
            Status = InvoiceStatus.Draft,
            Currency = "KRW",
        };

        if (existingInvoice is not null)
        {
            _db.InvoiceLineItems.RemoveRange(existingInvoice.LineItems);
            existingInvoice.LineItems.Clear();
        }
        else
        {
            _db.Invoices.Add(invoice);
        }

        foreach (var line in lineItems)
        {
            line.InvoiceId = invoice.Id;
            invoice.LineItems.Add(line);
        }

        invoice.SubtotalExcludingVat = invoice.LineItems.Sum(l => l.LineAmountExcludingVat);
        invoice.VatAmount = invoice.LineItems.Sum(l => l.VatAmount);
        invoice.TotalAmountIncludingVat = invoice.SubtotalExcludingVat + invoice.VatAmount;
        invoice.IssueDate = period.PeriodEndUtc.Date;
        invoice.DueDate = invoice.IssueDate.AddDays(contract.PaymentTermsDays);
        invoice.PaidAmount = 0m;
        invoice.OutstandingAmount = invoice.TotalAmountIncludingVat;
        invoice.UpdatedAtUtc = DateTime.UtcNow;

        period.Status = BillingPeriodStatus.Draft;
        period.CalculatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.System, "billing-engine",
            isNew ? AuditActions.InvoiceDraftCreated : AuditActions.InvoiceRecalculated,
            "Invoice", invoice.Id.ToString(), tenantId: contract.TenantId,
            metadata: new { invoice.InvoiceNumber, invoice.TotalAmountIncludingVat, lineCount = invoice.LineItems.Count }, ct: ct);

        return invoice;
    }

    public async Task<InvoicePreview> PreviewNextInvoiceAsync(Guid tenantId, DateTime nowUtc, CancellationToken ct = default)
    {
        var contract = await _db.CustomerContracts
            .Where(c => c.TenantId == tenantId && c.Status == ContractStatus.Active)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);
        if (contract is null)
        {
            return new InvoicePreview { HasActiveContract = false };
        }

        var rateCard = await _db.RateCards.Include(r => r.Items).FirstOrDefaultAsync(r => r.Id == contract.RateCardId, ct);
        if (rateCard is null)
        {
            return new InvoicePreview { HasActiveContract = true };
        }

        var cycle = ToCycleKind(contract.BillingCycle);
        var latestPeriod = await _db.BillingPeriods
            .Where(p => p.CustomerContractId == contract.Id)
            .OrderByDescending(p => p.PeriodStartUtc)
            .FirstOrDefaultAsync(ct);
        var periodStart = latestPeriod is null
            ? BillingCalculationEngine.AnchoredPeriodStart(contract.StartsOn, contract.BillingAnchorDay, cycle)
            : BillingCalculationEngine.NextPeriodStart(latestPeriod.PeriodStartUtc, contract.BillingAnchorDay, cycle);
        var periodEnd = BillingCalculationEngine.NextPeriodStart(periodStart, contract.BillingAnchorDay, cycle);

        var lineItems = await BuildLineItemsAsync(contract, new BillingPeriodRange(periodStart, periodEnd), rateCard, ct);

        return new InvoicePreview
        {
            HasActiveContract = true,
            PeriodStartUtc = periodStart,
            PeriodEndUtc = periodEnd,
            SubtotalExcludingVat = lineItems.Sum(l => l.LineAmountExcludingVat),
            VatAmount = lineItems.Sum(l => l.VatAmount),
            TotalAmountIncludingVat = lineItems.Sum(l => l.TotalAmountIncludingVat),
            Lines = lineItems.Select(l => new InvoicePreviewLine
            {
                LineType = l.LineType.ToString(),
                ProductCode = l.ProductCode,
                Description = l.Description,
                Quantity = l.Quantity,
                Unit = l.Unit,
                LineAmountExcludingVat = l.LineAmountExcludingVat,
                VatAmount = l.VatAmount,
                TotalAmountIncludingVat = l.TotalAmountIncludingVat,
            }).ToList(),
        };
    }

    /// <summary>
    /// 계약 라인 → InvoiceLineItem 목록 계산의 공통 코어. CalculateDraftInvoiceAsync(영속화)와
    /// PreviewNextInvoiceAsync(미리보기, 저장 안 함) 양쪽에서 재사용한다. 반환된 항목들은 아직
    /// InvoiceId가 설정되지 않은 상태다.
    /// </summary>
    private async Task<List<InvoiceLineItem>> BuildLineItemsAsync(
        CustomerContract contract, BillingPeriodRange period, RateCard rateCard, CancellationToken ct)
    {
        var activeLines = await _db.ContractLineItems
            .Where(l => l.CustomerContractId == contract.Id && l.IsActive
                && l.StartsOn < period.PeriodEndUtc
                && (l.EndsOn == null || l.EndsOn > period.PeriodStartUtc))
            .ToListAsync(ct);

        var productCodes = activeLines.Select(l => l.ProductCode).Distinct().ToList();
        var products = await _db.ProductCatalogItems
            .Where(p => productCodes.Contains(p.ProductCode))
            .ToDictionaryAsync(p => p.ProductCode, ct);

        var result = new List<InvoiceLineItem>();

        foreach (var line in activeLines)
        {
            products.TryGetValue(line.ProductCode, out var product);
            var description = product?.DisplayName ?? line.ProductCode;

            RateCardItem? rateItem = line.BillingType == ContractLineBillingType.Metered
                ? (product?.ServiceCode is { } productServiceCode
                    ? rateCard.Items.FirstOrDefault(i => i.ServiceCode == productServiceCode)
                    : null)
                : rateCard.Items.FirstOrDefault(i => i.ProductCode == line.ProductCode);

            if (rateItem is null)
            {
                continue; // 가격표에 아직 등록되지 않은 상품 — 관리자 설정 오류, 방어적으로 스킵.
            }

            var lineSnapshot = new ContractLineSnapshot
            {
                ProductCode = line.ProductCode,
                Quantity = line.Quantity,
                UnitPriceOverrideExcludingVat = line.UnitPriceOverrideExcludingVat,
                IncludedQuantityOverride = line.IncludedQuantityOverride,
                StartsOn = line.StartsOn,
                EndsOn = line.EndsOn,
            };
            var rateSnapshot = new RateSnapshot
            {
                RateCardVersion = rateCard.Version,
                UnitPriceExcludingVat = rateItem.UnitPriceExcludingVat,
                VatRate = rateItem.VatRate,
                RoundingRule = rateItem.RoundingRule,
                IncludedQuantity = rateItem.IncludedQuantity,
                OverageUnitPriceExcludingVat = rateItem.OverageUnitPriceExcludingVat,
            };

            decimal baseAmountForDiscount;

            switch (line.BillingType)
            {
                case ContractLineBillingType.Recurring:
                {
                    var calc = BillingCalculationEngine.CalculateRecurringOrOneTimeLine(lineSnapshot, rateSnapshot, period, contract.ProrationEnabled);
                    result.Add(new InvoiceLineItem
                    {
                        LineType = InvoiceLineType.Subscription,
                        ProductCode = line.ProductCode,
                        Description = description,
                        Quantity = line.Quantity,
                        Unit = rateItem.BillingUnit.ToString(),
                        UnitPriceExcludingVat = lineSnapshot.UnitPriceOverrideExcludingVat ?? rateSnapshot.UnitPriceExcludingVat,
                        LineAmountExcludingVat = calc.AmountExcludingVat,
                        VatRate = rateSnapshot.VatRate,
                        VatAmount = calc.VatAmount,
                        TotalAmountIncludingVat = calc.TotalIncludingVat,
                        UsagePeriodStartUtc = period.PeriodStartUtc,
                        UsagePeriodEndUtc = period.PeriodEndUtc,
                        SourceReferenceType = "ContractLineItem",
                        SourceReferenceId = line.Id.ToString(),
                        RateCardVersion = rateCard.Version,
                    });
                    baseAmountForDiscount = calc.AmountExcludingVat;
                    break;
                }
                case ContractLineBillingType.OneTime:
                {
                    // 일회성 비용은 과거 어떤 확정/미확정 Invoice에서든 이 line에 대해 이미 청구됐으면 다시 청구하지 않는다.
                    var alreadyBilled = await _db.InvoiceLineItems
                        .Include(li => li.Invoice)
                        .AnyAsync(li => li.SourceReferenceType == "ContractLineItem"
                            && li.SourceReferenceId == line.Id.ToString()
                            && li.LineType == InvoiceLineType.OneTime
                            && li.Invoice!.Status != InvoiceStatus.Voided, ct);
                    if (alreadyBilled)
                    {
                        baseAmountForDiscount = 0m;
                        break;
                    }

                    var calc = BillingCalculationEngine.CalculateRecurringOrOneTimeLine(lineSnapshot, rateSnapshot, period, prorationEnabled: false);
                    result.Add(new InvoiceLineItem
                    {
                        LineType = InvoiceLineType.OneTime,
                        ProductCode = line.ProductCode,
                        Description = description,
                        Quantity = line.Quantity,
                        Unit = rateItem.BillingUnit.ToString(),
                        UnitPriceExcludingVat = lineSnapshot.UnitPriceOverrideExcludingVat ?? rateSnapshot.UnitPriceExcludingVat,
                        LineAmountExcludingVat = calc.AmountExcludingVat,
                        VatRate = rateSnapshot.VatRate,
                        VatAmount = calc.VatAmount,
                        TotalAmountIncludingVat = calc.TotalIncludingVat,
                        SourceReferenceType = "ContractLineItem",
                        SourceReferenceId = line.Id.ToString(),
                        RateCardVersion = rateCard.Version,
                    });
                    baseAmountForDiscount = calc.AmountExcludingVat;
                    break;
                }
                case ContractLineBillingType.Metered:
                {
                    // SQLite(테스트 in-memory DB)가 decimal Sum을 SQL로 번역하지 못하므로,
                    // 해당 기간의 수량만 클라이언트로 가져와 메모리에서 합산한다(Postgres에서도 동일하게 동작).
                    var serviceCode = product?.ServiceCode;
                    var consumed = serviceCode is null
                        ? 0m
                        : (await _db.UsageEvents
                            .Where(e => e.TenantId == contract.TenantId && e.ServiceCode == serviceCode
                                && e.Status == UsageEventStatus.Accepted
                                && e.OccurredAtUtc >= period.PeriodStartUtc && e.OccurredAtUtc < period.PeriodEndUtc)
                            .Select(e => e.Quantity)
                            .ToListAsync(ct)).Sum();

                    var calc = BillingCalculationEngine.CalculateMeteredLine(lineSnapshot, rateSnapshot, consumed);
                    if (calc.OverageQuantity > 0m)
                    {
                        result.Add(new InvoiceLineItem
                        {
                            LineType = InvoiceLineType.Usage,
                            ProductCode = line.ProductCode,
                            Description = description,
                            Quantity = calc.OverageQuantity,
                            Unit = rateItem.BillingUnit.ToString(),
                            UnitPriceExcludingVat = rateSnapshot.OverageUnitPriceExcludingVat ?? rateSnapshot.UnitPriceExcludingVat,
                            LineAmountExcludingVat = calc.AmountExcludingVat,
                            VatRate = rateSnapshot.VatRate,
                            VatAmount = calc.VatAmount,
                            TotalAmountIncludingVat = calc.TotalIncludingVat,
                            UsagePeriodStartUtc = period.PeriodStartUtc,
                            UsagePeriodEndUtc = period.PeriodEndUtc,
                            SourceReferenceType = "RateCardItem",
                            SourceReferenceId = rateItem.Id.ToString(),
                            RateCardVersion = rateCard.Version,
                        });
                    }
                    baseAmountForDiscount = calc.AmountExcludingVat;
                    break;
                }
                default:
                    baseAmountForDiscount = 0m;
                    break;
            }

            if (line.DiscountType != DiscountType.None && baseAmountForDiscount > 0m)
            {
                var discount = BillingCalculationEngine.ApplyDiscount(
                    baseAmountForDiscount, ToDiscountKind(line.DiscountType), line.DiscountValue, rateItem.RoundingRule);
                if (discount.AmountExcludingVat > 0m)
                {
                    var discountVat = RoundingPolicy.Apply(discount.AmountExcludingVat * rateSnapshot.VatRate, rateItem.RoundingRule);
                    result.Add(new InvoiceLineItem
                    {
                        LineType = InvoiceLineType.Discount,
                        ProductCode = line.ProductCode,
                        Description = $"할인: {description}",
                        Quantity = 1m,
                        Unit = "EA",
                        UnitPriceExcludingVat = -discount.AmountExcludingVat,
                        LineAmountExcludingVat = -discount.AmountExcludingVat,
                        VatRate = rateSnapshot.VatRate,
                        VatAmount = -discountVat,
                        TotalAmountIncludingVat = -(discount.AmountExcludingVat + discountVat),
                        SourceReferenceType = "ContractLineItem",
                        SourceReferenceId = line.Id.ToString(),
                        RateCardVersion = rateCard.Version,
                    });
                }
            }
        }

        return result;
    }

    private async Task<string> GenerateInvoiceNumberAsync(CustomerContract contract, BillingPeriod period, CancellationToken ct)
    {
        string candidate;
        do
        {
            var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            candidate = $"INV-{period.PeriodStartUtc:yyyyMM}-{contract.ContractNumber}-{suffix}";
        } while (await _db.Invoices.AnyAsync(i => i.InvoiceNumber == candidate, ct));

        return candidate;
    }
}
