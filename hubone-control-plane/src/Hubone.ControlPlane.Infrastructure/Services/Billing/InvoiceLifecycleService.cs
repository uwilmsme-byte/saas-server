using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

public sealed class InvoiceLifecycleService : IInvoiceLifecycleService
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;
    private readonly IPaymentProvider _paymentProvider;

    public InvoiceLifecycleService(ControlPlaneDbContext db, IAuditLogService auditLog, IPaymentProvider paymentProvider)
    {
        _db = db;
        _auditLog = auditLog;
        _paymentProvider = paymentProvider;
    }

    public async Task<Invoice> SubmitForReviewAsync(Guid invoiceId, string actorId, CancellationToken ct = default)
    {
        var invoice = await GetInvoiceOrThrowAsync(invoiceId, ct);
        if (invoice.Status != InvoiceStatus.Draft)
        {
            throw new BillingConflictException("INVOICE_NOT_DRAFT", "Draft 상태의 Invoice만 검토 대기로 전환할 수 있습니다.");
        }

        invoice.Status = InvoiceStatus.ReadyForReview;
        invoice.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.InvoiceSubmittedForReview,
            "Invoice", invoice.Id.ToString(), tenantId: invoice.TenantId, ct: ct);

        return invoice;
    }

    public async Task<Invoice> IssueAsync(Guid invoiceId, string actorId, CancellationToken ct = default)
    {
        var invoice = await GetInvoiceOrThrowAsync(invoiceId, ct);
        if (invoice.Status is not (InvoiceStatus.Draft or InvoiceStatus.ReadyForReview))
        {
            throw new BillingConflictException("INVOICE_NOT_ISSUABLE", "Draft/ReadyForReview 상태의 Invoice만 발행할 수 있습니다.");
        }

        var now = DateTime.UtcNow;
        invoice.Status = InvoiceStatus.Issued;
        invoice.IssuedAtUtc = now;
        invoice.UpdatedAtUtc = now;

        var period = await _db.BillingPeriods.FirstOrDefaultAsync(p => p.Id == invoice.BillingPeriodId, ct);
        if (period is not null)
        {
            period.Status = BillingPeriodStatus.Finalized;
            period.FinalizedAtUtc = now;
        }

        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.InvoiceIssued,
            "Invoice", invoice.Id.ToString(), tenantId: invoice.TenantId,
            metadata: new { invoice.InvoiceNumber, invoice.TotalAmountIncludingVat }, ct: ct);

        return invoice;
    }

    public async Task<Invoice> VoidAsync(Guid invoiceId, string actorId, string reason, CancellationToken ct = default)
    {
        var invoice = await GetInvoiceOrThrowAsync(invoiceId, ct);
        if (invoice.Status is InvoiceStatus.Paid or InvoiceStatus.Voided)
        {
            throw new BillingConflictException("INVOICE_CANNOT_VOID", "완납되었거나 이미 취소된 Invoice는 void할 수 없습니다.");
        }

        var now = DateTime.UtcNow;
        var wasIssued = invoice.Status is not (InvoiceStatus.Draft or InvoiceStatus.ReadyForReview);
        invoice.Status = InvoiceStatus.Voided;
        invoice.UpdatedAtUtc = now;

        var period = await _db.BillingPeriods.FirstOrDefaultAsync(p => p.Id == invoice.BillingPeriodId, ct);
        if (period is not null && period.Status == BillingPeriodStatus.Finalized)
        {
            // void 후 같은 기간에 재계산/재발행할 수 있도록 다시 열어준다 — voided invoice는 이력으로 그대로 남는다.
            period.Status = BillingPeriodStatus.Draft;
        }

        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.InvoiceVoided,
            "Invoice", invoice.Id.ToString(), tenantId: invoice.TenantId,
            metadata: new { invoice.InvoiceNumber, reason, wasIssued }, ct: ct);

        return invoice;
    }

    public async Task<PaymentRecord> RecordPaymentAsync(
        Guid invoiceId, PaymentMethod method, decimal amount, DateTime paidAtUtc,
        string? referenceNumber, string actorId, string? notesInternal, CancellationToken ct = default)
    {
        var invoice = await GetInvoiceOrThrowAsync(invoiceId, ct);
        if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.ReadyForReview or InvoiceStatus.Voided or InvoiceStatus.Paid)
        {
            throw new BillingConflictException("INVOICE_NOT_PAYABLE", "발행되었고 아직 완납되지 않은 Invoice에만 입금을 기록할 수 있습니다.");
        }
        if (amount <= 0m)
        {
            throw new BillingConflictException("INVALID_PAYMENT_AMOUNT", "입금액은 0보다 커야 합니다.");
        }

        var payment = new PaymentRecord
        {
            InvoiceId = invoiceId,
            PaymentMethod = method,
            Amount = amount,
            PaidAtUtc = paidAtUtc,
            ReferenceNumber = referenceNumber,
            RecordedByAdminId = actorId,
            NotesInternal = notesInternal,
        };
        _db.PaymentRecords.Add(payment);
        await _db.SaveChangesAsync(ct);

        var statusResult = await _paymentProvider.GetPaymentStatusAsync(invoiceId.ToString(), ct);
        invoice.PaidAmount = statusResult.PaidAmount;
        invoice.OutstandingAmount = statusResult.OutstandingAmount;
        invoice.Status = statusResult.Status switch
        {
            PaymentStatus.Paid => InvoiceStatus.Paid,
            PaymentStatus.PartiallyPaid => InvoiceStatus.PartiallyPaid,
            _ => invoice.Status,
        };
        invoice.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, actorId, AuditActions.PaymentRecorded,
            "PaymentRecord", payment.Id.ToString(), tenantId: invoice.TenantId,
            metadata: new { invoice.InvoiceNumber, amount, invoice.Status }, ct: ct);

        return payment;
    }

    public async Task<BillingAdjustment> AddAdjustmentAsync(
        Guid tenantId, Guid? invoiceId, BillingAdjustmentType type, decimal amountExcludingVat, decimal vatRate,
        string reasonCode, string reasonDescription, string approvedByAdminId, CancellationToken ct = default)
    {
        Invoice? invoice = null;
        decimal? outstandingBefore = null, outstandingAfter = null;

        if (invoiceId.HasValue)
        {
            invoice = await GetInvoiceOrThrowAsync(invoiceId.Value, ct);
            outstandingBefore = invoice.OutstandingAmount;

            var totalImpact = amountExcludingVat * (1 + vatRate);
            invoice.OutstandingAmount = type switch
            {
                BillingAdjustmentType.Credit or BillingAdjustmentType.Waiver
                    => Math.Max(0m, invoice.OutstandingAmount - totalImpact),
                BillingAdjustmentType.Debit => invoice.OutstandingAmount + totalImpact,
                _ => invoice.OutstandingAmount, // RefundPending — 기록만, 금액 변경 없음
            };

            if (type is BillingAdjustmentType.Credit or BillingAdjustmentType.Waiver
                && invoice.OutstandingAmount <= 0m
                && invoice.Status is not (InvoiceStatus.Paid or InvoiceStatus.Voided))
            {
                invoice.Status = InvoiceStatus.WrittenOff;
            }

            outstandingAfter = invoice.OutstandingAmount;
            invoice.UpdatedAtUtc = DateTime.UtcNow;
        }

        var adjustment = new BillingAdjustment
        {
            TenantId = tenantId,
            InvoiceId = invoiceId,
            AdjustmentType = type,
            AmountExcludingVat = amountExcludingVat,
            VatRate = vatRate,
            ReasonCode = reasonCode,
            ReasonDescription = reasonDescription,
            ApprovedByAdminId = approvedByAdminId,
        };
        _db.BillingAdjustments.Add(adjustment);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, approvedByAdminId, AuditActions.AdjustmentCreated,
            "BillingAdjustment", adjustment.Id.ToString(), tenantId: tenantId,
            metadata: new { invoiceId, type = type.ToString(), amountExcludingVat, reasonCode, outstandingBefore, outstandingAfter },
            ct: ct);

        return adjustment;
    }

    private async Task<Invoice> GetInvoiceOrThrowAsync(Guid invoiceId, CancellationToken ct)
        => await _db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId, ct)
            ?? throw new BillingNotFoundException("Invoice not found.");
}
