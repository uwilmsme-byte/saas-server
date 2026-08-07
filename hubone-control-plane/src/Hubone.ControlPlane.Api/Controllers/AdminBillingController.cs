using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 청구 주기 생성/조회, Invoice 검토·발행·void·재계산, 입금 기록, 수동 조정, 미수금/매출 대시보드.
/// 상태 전이는 <see cref="IBillingCalculationService"/>/<see cref="IInvoiceLifecycleService"/>에 위임한다.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminBillingController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IBillingCalculationService _calculation;
    private readonly IInvoiceLifecycleService _lifecycle;

    public AdminBillingController(ControlPlaneDbContext db, IBillingCalculationService calculation, IInvoiceLifecycleService lifecycle)
    {
        _db = db;
        _calculation = calculation;
        _lifecycle = lifecycle;
    }

    [HttpPost("billing-periods/generate")]
    public async Task<ActionResult<List<BillingPeriodResponse>>> GeneratePeriods([FromBody] GenerateBillingPeriodsRequest? request, CancellationToken ct)
    {
        var periods = await _calculation.GeneratePeriodsAsync(request?.ContractId, DateTime.UtcNow, ct);
        return Ok(periods.Select(MapPeriod).ToList());
    }

    [HttpGet("billing-periods")]
    public async Task<ActionResult<List<BillingPeriodResponse>>> ListPeriods(
        [FromQuery] Guid? contractId, [FromQuery] string? status, CancellationToken ct)
    {
        var query = _db.BillingPeriods.AsNoTracking().AsQueryable();
        if (contractId.HasValue) query = query.Where(p => p.CustomerContractId == contractId.Value);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<BillingPeriodStatus>(status, true, out var parsed))
        {
            query = query.Where(p => p.Status == parsed);
        }
        var periods = await query.OrderByDescending(p => p.PeriodStartUtc).Take(500).ToListAsync(ct);
        return Ok(periods.Select(MapPeriod).ToList());
    }

    [HttpPost("invoices/{invoiceId:guid}/recalculate")]
    public async Task<ActionResult<InvoiceResponse>> Recalculate(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null) return NotFound();

        try
        {
            var recalculated = await _calculation.CalculateDraftInvoiceAsync(invoice.BillingPeriodId, ct);
            return Ok(await MapInvoiceWithLinesAsync(recalculated.Id, ct));
        }
        catch (BillingConflictException ex) { return Conflict(new { errorCode = ex.ErrorCode, ex.Message }); }
    }

    [HttpPost("invoices/{invoiceId:guid}/submit-for-review")]
    public async Task<ActionResult<InvoiceResponse>> SubmitForReview(Guid invoiceId, CancellationToken ct)
    {
        try
        {
            await _lifecycle.SubmitForReviewAsync(invoiceId, AdminActorId(), ct);
            return Ok(await MapInvoiceWithLinesAsync(invoiceId, ct));
        }
        catch (BillingNotFoundException) { return NotFound(); }
        catch (BillingConflictException ex) { return Conflict(new { errorCode = ex.ErrorCode, ex.Message }); }
    }

    [HttpPost("invoices/{invoiceId:guid}/issue")]
    public async Task<ActionResult<InvoiceResponse>> Issue(Guid invoiceId, CancellationToken ct)
    {
        try
        {
            await _lifecycle.IssueAsync(invoiceId, AdminActorId(), ct);
            return Ok(await MapInvoiceWithLinesAsync(invoiceId, ct));
        }
        catch (BillingNotFoundException) { return NotFound(); }
        catch (BillingConflictException ex) { return Conflict(new { errorCode = ex.ErrorCode, ex.Message }); }
    }

    [HttpPost("invoices/{invoiceId:guid}/void")]
    public async Task<ActionResult<InvoiceResponse>> Void(Guid invoiceId, [FromBody] VoidInvoiceRequest request, CancellationToken ct)
    {
        try
        {
            await _lifecycle.VoidAsync(invoiceId, AdminActorId(), request.Reason, ct);
            return Ok(await MapInvoiceWithLinesAsync(invoiceId, ct));
        }
        catch (BillingNotFoundException) { return NotFound(); }
        catch (BillingConflictException ex) { return Conflict(new { errorCode = ex.ErrorCode, ex.Message }); }
    }

    [HttpGet("invoices")]
    public async Task<ActionResult<List<InvoiceResponse>>> ListInvoices(
        [FromQuery] Guid? tenantId, [FromQuery] string? status, [FromQuery] int limit, CancellationToken ct)
    {
        var query = _db.Invoices.AsNoTracking().AsQueryable();
        if (tenantId.HasValue) query = query.Where(i => i.TenantId == tenantId.Value);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<InvoiceStatus>(status, true, out var parsed))
        {
            query = query.Where(i => i.Status == parsed);
        }
        var take = Math.Clamp(limit == 0 ? 100 : limit, 1, 1000);
        var invoices = await query.OrderByDescending(i => i.CreatedAtUtc).Take(take).ToListAsync(ct);
        return Ok(invoices.Select(i => MapInvoice(i, includeLines: false)).ToList());
    }

    [HttpGet("invoices/{invoiceId:guid}")]
    public async Task<ActionResult<InvoiceResponse>> GetInvoice(Guid invoiceId, CancellationToken ct)
    {
        var response = await MapInvoiceWithLinesAsync(invoiceId, ct);
        return response is null ? NotFound() : Ok(response);
    }

    [HttpPost("invoices/{invoiceId:guid}/payments")]
    public async Task<ActionResult<PaymentRecordResponse>> RecordPayment(Guid invoiceId, [FromBody] RecordPaymentRequest request, CancellationToken ct)
    {
        if (!Enum.TryParse<PaymentMethod>(request.PaymentMethod, true, out var method))
        {
            return BadRequest(new { errorCode = "INVALID_PAYMENT_METHOD" });
        }

        try
        {
            var payment = await _lifecycle.RecordPaymentAsync(
                invoiceId, method, request.Amount, request.PaidAtUtc ?? DateTime.UtcNow,
                request.ReferenceNumber, AdminActorId(), request.NotesInternal, ct);
            return Ok(MapPayment(payment));
        }
        catch (BillingNotFoundException) { return NotFound(); }
        catch (BillingConflictException ex) { return Conflict(new { errorCode = ex.ErrorCode, ex.Message }); }
    }

    [HttpPost("invoices/{invoiceId:guid}/adjustments")]
    public async Task<ActionResult<BillingAdjustmentResponse>> AddAdjustmentForInvoice(
        Guid invoiceId, [FromBody] AddAdjustmentRequest request, CancellationToken ct)
    {
        var invoice = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null) return NotFound();
        return await AddAdjustmentInternalAsync(invoice.TenantId, invoiceId, request, ct);
    }

    [HttpPost("adjustments")]
    public async Task<ActionResult<BillingAdjustmentResponse>> AddAdjustment([FromQuery] Guid tenantId, [FromBody] AddAdjustmentRequest request, CancellationToken ct)
    {
        if (!await _db.Tenants.AnyAsync(t => t.Id == tenantId, ct)) return NotFound(new { errorCode = "TENANT_NOT_FOUND" });
        return await AddAdjustmentInternalAsync(tenantId, request.InvoiceId, request, ct);
    }

    private async Task<ActionResult<BillingAdjustmentResponse>> AddAdjustmentInternalAsync(
        Guid tenantId, Guid? invoiceId, AddAdjustmentRequest request, CancellationToken ct)
    {
        if (!Enum.TryParse<BillingAdjustmentType>(request.AdjustmentType, true, out var type))
        {
            return BadRequest(new { errorCode = "INVALID_ADJUSTMENT_TYPE" });
        }
        if (request.AmountExcludingVat <= 0m)
        {
            return BadRequest(new { errorCode = "INVALID_AMOUNT" });
        }

        try
        {
            var adjustment = await _lifecycle.AddAdjustmentAsync(
                tenantId, invoiceId, type, request.AmountExcludingVat, request.VatRate,
                request.ReasonCode, request.ReasonDescription, AdminActorId(), ct);
            return Ok(MapAdjustment(adjustment));
        }
        catch (BillingNotFoundException) { return NotFound(); }
    }

    [HttpGet("receivables")]
    public async Task<ActionResult<List<ReceivableItem>>> GetReceivables(CancellationToken ct)
    {
        var openInvoices = await _db.Invoices.AsNoTracking()
            .Where(i => i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartiallyPaid || i.Status == InvoiceStatus.Overdue)
            .ToListAsync(ct);

        var tenantIds = openInvoices.Select(i => i.TenantId).Distinct().ToList();
        var tenantNames = await _db.Tenants.AsNoTracking()
            .Where(t => tenantIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        var result = openInvoices.GroupBy(i => i.TenantId)
            .Select(g => new ReceivableItem
            {
                TenantId = g.Key,
                TenantName = tenantNames.GetValueOrDefault(g.Key, "(unknown)"),
                OutstandingAmount = g.Sum(i => i.OutstandingAmount),
                InvoiceCount = g.Count(),
            })
            .OrderByDescending(r => r.OutstandingAmount)
            .ToList();

        return Ok(result);
    }

    [HttpGet("billing/summary")]
    public async Task<ActionResult<BillingSummaryResponse>> GetSummary(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var activeContractCount = await _db.CustomerContracts.CountAsync(c => c.Status == ContractStatus.Active, ct);

        // MRR 추정: Active 계약의 활성 Recurring 라인 × (override 단가 ?? 가격표 단가). Monthly가 아닌
        // 계약(Quarterly/Yearly)까지 정확히 월할산하려면 BillingCycle별 나눗셈이 더 필요하나,
        // 이번 단계는 "추정치"로 명시하고 단순 합산만 한다.
        var recurringLines = await _db.CustomerContracts.AsNoTracking()
            .Where(c => c.Status == ContractStatus.Active)
            .Join(_db.ContractLineItems.Where(l => l.IsActive && l.BillingType == ContractLineBillingType.Recurring),
                c => c.Id, l => l.CustomerContractId,
                (c, l) => new { c.RateCardId, l.ProductCode, l.Quantity, l.UnitPriceOverrideExcludingVat })
            .ToListAsync(ct);
        var rateCardIds = recurringLines.Select(x => x.RateCardId).Distinct().ToList();
        var rateItemsByKey = (await _db.RateCardItems.AsNoTracking()
                .Where(i => rateCardIds.Contains(i.RateCardId) && i.ProductCode != null)
                .ToListAsync(ct))
            .ToDictionary(i => (i.RateCardId, ProductCode: i.ProductCode!));
        var mrrEstimate = recurringLines.Sum(x => x.Quantity * (x.UnitPriceOverrideExcludingVat
            ?? (rateItemsByKey.TryGetValue((x.RateCardId, x.ProductCode), out var rateItem) ? rateItem.UnitPriceExcludingVat : 0m)));

        var thisMonthLines = await _db.InvoiceLineItems.AsNoTracking()
            .Where(l => l.CreatedAtUtc >= monthStart)
            .ToListAsync(ct);
        var subscriptionRevenue = thisMonthLines.Where(l => l.LineType == InvoiceLineType.Subscription).Sum(l => l.TotalAmountIncludingVat);
        var usageRevenue = thisMonthLines.Where(l => l.LineType == InvoiceLineType.Usage).Sum(l => l.TotalAmountIncludingVat);

        var draftInvoiceCount = await _db.Invoices.CountAsync(i => i.Status == InvoiceStatus.Draft, ct);
        var overdueInvoiceCount = await _db.Invoices.CountAsync(i => i.Status == InvoiceStatus.Overdue, ct);
        var totalOutstanding = (await _db.Invoices.AsNoTracking()
            .Where(i => i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartiallyPaid || i.Status == InvoiceStatus.Overdue)
            .Select(i => i.OutstandingAmount).ToListAsync(ct)).Sum();

        var graceEndingSoonCount = await _db.BillingAlerts.AsNoTracking()
            .Where(a => a.AlertType == BillingAlertType.ContractGracePeriodEnding && !a.Acknowledged)
            .Select(a => a.CustomerContractId).Distinct().CountAsync(ct);

        return Ok(new BillingSummaryResponse
        {
            ActiveContractCount = activeContractCount,
            MonthlyRecurringRevenueEstimate = mrrEstimate,
            ThisMonthSubscriptionRevenue = subscriptionRevenue,
            ThisMonthUsageRevenue = usageRevenue,
            DraftInvoiceCount = draftInvoiceCount,
            OverdueInvoiceCount = overdueInvoiceCount,
            TotalOutstandingAmount = totalOutstanding,
            ContractsGraceEndingSoonCount = graceEndingSoonCount,
        });
    }

    [HttpGet("billing/revenue-by-product")]
    public async Task<ActionResult<List<RevenueByProductItem>>> GetRevenueByProduct(
        [FromQuery] DateTime? fromUtc, [FromQuery] DateTime? toUtc, CancellationToken ct)
    {
        var query = _db.InvoiceLineItems.AsNoTracking().Where(l => l.LineType != InvoiceLineType.Discount);
        if (fromUtc.HasValue) query = query.Where(l => l.CreatedAtUtc >= fromUtc.Value);
        if (toUtc.HasValue) query = query.Where(l => l.CreatedAtUtc < toUtc.Value);

        var lines = await query.ToListAsync(ct);
        var result = lines.GroupBy(l => l.ProductCode)
            .Select(g => new RevenueByProductItem
            {
                ProductCode = g.Key,
                TotalAmountIncludingVat = g.Sum(l => l.TotalAmountIncludingVat),
                LineCount = g.Count(),
            })
            .OrderByDescending(r => r.TotalAmountIncludingVat)
            .ToList();

        return Ok(result);
    }

    [HttpGet("billing/usage-cost-summary")]
    public async Task<ActionResult<List<UsageCostSummaryItem>>> GetUsageCostSummary(
        [FromQuery] DateTime? fromUtc, [FromQuery] DateTime? toUtc, CancellationToken ct)
    {
        var query = _db.InvoiceLineItems.AsNoTracking().Where(l => l.LineType == InvoiceLineType.Usage);
        if (fromUtc.HasValue) query = query.Where(l => l.CreatedAtUtc >= fromUtc.Value);
        if (toUtc.HasValue) query = query.Where(l => l.CreatedAtUtc < toUtc.Value);

        var lines = await query.ToListAsync(ct);
        var result = lines.GroupBy(l => l.ProductCode)
            .Select(g => new UsageCostSummaryItem
            {
                ProductCode = g.Key,
                TotalQuantity = g.Sum(l => l.Quantity),
                TotalAmountIncludingVat = g.Sum(l => l.TotalAmountIncludingVat),
            })
            .OrderByDescending(r => r.TotalAmountIncludingVat)
            .ToList();

        return Ok(result);
    }

    private async Task<InvoiceResponse?> MapInvoiceWithLinesAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await _db.Invoices.AsNoTracking().Include(i => i.LineItems).FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        return invoice is null ? null : MapInvoice(invoice, includeLines: true);
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static BillingPeriodResponse MapPeriod(BillingPeriod p) => new()
    {
        Id = p.Id,
        CustomerContractId = p.CustomerContractId,
        PeriodStartUtc = p.PeriodStartUtc,
        PeriodEndUtc = p.PeriodEndUtc,
        Status = p.Status.ToString(),
        CalculatedAtUtc = p.CalculatedAtUtc,
        FinalizedAtUtc = p.FinalizedAtUtc,
    };

    private static InvoiceResponse MapInvoice(Invoice i, bool includeLines) => new()
    {
        Id = i.Id,
        InvoiceNumber = i.InvoiceNumber,
        TenantId = i.TenantId,
        CustomerContractId = i.CustomerContractId,
        BillingPeriodId = i.BillingPeriodId,
        Status = i.Status.ToString(),
        IssueDate = i.IssueDate,
        DueDate = i.DueDate,
        Currency = i.Currency,
        SubtotalExcludingVat = i.SubtotalExcludingVat,
        VatAmount = i.VatAmount,
        TotalAmountIncludingVat = i.TotalAmountIncludingVat,
        PaidAmount = i.PaidAmount,
        OutstandingAmount = i.OutstandingAmount,
        IssuedAtUtc = i.IssuedAtUtc,
        LineItems = includeLines ? i.LineItems.Select(MapLine).ToList() : null,
    };

    private static InvoiceLineItemResponse MapLine(InvoiceLineItem l) => new()
    {
        Id = l.Id,
        LineType = l.LineType.ToString(),
        ProductCode = l.ProductCode,
        Description = l.Description,
        Quantity = l.Quantity,
        Unit = l.Unit,
        UnitPriceExcludingVat = l.UnitPriceExcludingVat,
        LineAmountExcludingVat = l.LineAmountExcludingVat,
        VatRate = l.VatRate,
        VatAmount = l.VatAmount,
        TotalAmountIncludingVat = l.TotalAmountIncludingVat,
        UsagePeriodStartUtc = l.UsagePeriodStartUtc,
        UsagePeriodEndUtc = l.UsagePeriodEndUtc,
        SourceReferenceType = l.SourceReferenceType,
        SourceReferenceId = l.SourceReferenceId,
        RateCardVersion = l.RateCardVersion,
    };

    private static PaymentRecordResponse MapPayment(PaymentRecord p) => new()
    {
        Id = p.Id,
        InvoiceId = p.InvoiceId,
        PaymentMethod = p.PaymentMethod.ToString(),
        Amount = p.Amount,
        PaidAtUtc = p.PaidAtUtc,
        ReferenceNumber = p.ReferenceNumber,
        RecordedByAdminId = p.RecordedByAdminId,
    };

    private static BillingAdjustmentResponse MapAdjustment(BillingAdjustment a) => new()
    {
        Id = a.Id,
        TenantId = a.TenantId,
        InvoiceId = a.InvoiceId,
        AdjustmentType = a.AdjustmentType.ToString(),
        AmountExcludingVat = a.AmountExcludingVat,
        VatRate = a.VatRate,
        ReasonCode = a.ReasonCode,
        ReasonDescription = a.ReasonDescription,
        ApprovedByAdminId = a.ApprovedByAdminId,
        CreatedAtUtc = a.CreatedAtUtc,
    };
}
