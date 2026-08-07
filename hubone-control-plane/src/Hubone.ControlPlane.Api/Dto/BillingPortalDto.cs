namespace Hubone.ControlPlane.Api.Dto;

// 병원용 조회 API 전용 DTO. 운영자 내부 할인율/원가/다른 병원 정보/관리자 메모는 절대 포함하지 않는다
// (RateCardId, NotesInternal, SourceReferenceId, RateCardVersion, ApprovedByAdminId 등은 여기 없다).

public sealed class PortalSubscriptionResponse
{
    public required string ContractNumber { get; set; }
    public required string Status { get; set; }
    public required string BillingCycle { get; set; }
    public DateTime StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public DateTime? NextBillingDate { get; set; }

    /// <summary>구독 기능 제한이 예정/진행 중이면 사유와 grace 종료일을 안내한다(운영자 내부 사유코드는 노출 안 함).</summary>
    public bool SubscriptionFeatureRestrictionPending { get; set; }
    public DateTime? GraceEndsAtUtc { get; set; }
}

public sealed class PortalInvoiceSummaryResponse
{
    public Guid Id { get; set; }
    public required string InvoiceNumber { get; set; }
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public required string Status { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal OutstandingAmount { get; set; }
}

public sealed class PortalInvoiceLineResponse
{
    public required string LineType { get; set; }
    public required string ProductCode { get; set; }
    public required string Description { get; set; }
    public decimal Quantity { get; set; }
    public required string Unit { get; set; }
    public decimal LineAmountExcludingVat { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }
}

public sealed class PortalInvoiceDetailResponse
{
    public Guid Id { get; set; }
    public required string InvoiceNumber { get; set; }
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public required string Status { get; set; }
    public required string Currency { get; set; }
    public decimal SubtotalExcludingVat { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal OutstandingAmount { get; set; }
    public List<PortalInvoiceLineResponse> Lines { get; set; } = new();
}

public sealed class PortalEstimatedNextBillResponse
{
    public bool HasActiveContract { get; set; }
    public bool IsFinal { get; set; } = false; // 항상 false — 확정 청구가 아님을 명시
    public DateTime? PeriodStartUtc { get; set; }
    public DateTime? PeriodEndUtc { get; set; }
    public decimal EstimatedSubtotalExcludingVat { get; set; }
    public decimal EstimatedVatAmount { get; set; }
    public decimal EstimatedTotalAmountIncludingVat { get; set; }
}
