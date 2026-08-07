using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

public interface IInvoiceLifecycleService
{
    Task<Invoice> SubmitForReviewAsync(Guid invoiceId, string actorId, CancellationToken ct = default);

    /// <summary>Draft/ReadyForReview → Issued. 이 시점부터 InvoiceLineItem은 절대 수정되지 않는다.</summary>
    Task<Invoice> IssueAsync(Guid invoiceId, string actorId, CancellationToken ct = default);

    /// <summary>Paid를 제외한 모든 상태 → Voided. 라인은 그대로 남긴다(이력 보존).</summary>
    Task<Invoice> VoidAsync(Guid invoiceId, string actorId, string reason, CancellationToken ct = default);

    Task<PaymentRecord> RecordPaymentAsync(
        Guid invoiceId, PaymentMethod method, decimal amount, DateTime paidAtUtc,
        string? referenceNumber, string actorId, string? notesInternal, CancellationToken ct = default);

    /// <summary>확정된 InvoiceLineItem은 절대 수정하지 않고 이 조정만 남긴다. invoiceId가 있으면 OutstandingAmount에 반영한다.</summary>
    Task<BillingAdjustment> AddAdjustmentAsync(
        Guid tenantId, Guid? invoiceId, BillingAdjustmentType type, decimal amountExcludingVat, decimal vatRate,
        string reasonCode, string reasonDescription, string approvedByAdminId, CancellationToken ct = default);
}
