namespace Hubone.ControlPlane.Api.Dto;

// ---- Products ----

public sealed class CreateProductRequest
{
    public required string ProductCode { get; set; }
    public required string DisplayName { get; set; }
    public required string ProductType { get; set; }
    public required string BillingUnit { get; set; }
    public string? ServiceCode { get; set; }
    public string? DefaultFeatureCodesJson { get; set; }
}

public sealed class UpdateProductRequest
{
    public required string DisplayName { get; set; }
    public bool IsActive { get; set; }
    public string? DefaultFeatureCodesJson { get; set; }
}

public sealed class ProductResponse
{
    public Guid Id { get; set; }
    public required string ProductCode { get; set; }
    public required string DisplayName { get; set; }
    public required string ProductType { get; set; }
    public required string BillingUnit { get; set; }
    public string? ServiceCode { get; set; }
    public string? DefaultFeatureCodesJson { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

// ---- Contracts ----

public sealed class ContractLineItemRequest
{
    public required string ProductCode { get; set; }
    public decimal Quantity { get; set; } = 1m;
    public required string BillingType { get; set; }
    public decimal? UnitPriceOverrideExcludingVat { get; set; }
    public decimal? IncludedQuantityOverride { get; set; }
    public string DiscountType { get; set; } = "None";
    public decimal? DiscountValue { get; set; }
    public DateTime? StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
}

public sealed class CreateContractRequest
{
    public string? ContractNumber { get; set; }
    public DateTime StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public string BillingCycle { get; set; } = "Monthly";
    public int BillingAnchorDay { get; set; } = 1;
    public required Guid RateCardId { get; set; }
    public int PaymentTermsDays { get; set; } = 15;
    public int GraceDays { get; set; } = 14;
    public bool ProrationEnabled { get; set; } = true;
    public string? NotesInternal { get; set; }
    public List<ContractLineItemRequest> LineItems { get; set; } = new();
}

public sealed class UpdateContractRequest
{
    public DateTime? EndsOn { get; set; }
    public int BillingAnchorDay { get; set; }
    public int PaymentTermsDays { get; set; }
    public int GraceDays { get; set; }
    public bool ProrationEnabled { get; set; }
    public string? NotesInternal { get; set; }
    public List<ContractLineItemRequest> LineItems { get; set; } = new();
}

public sealed class ContractLineItemResponse
{
    public Guid Id { get; set; }
    public required string ProductCode { get; set; }
    public decimal Quantity { get; set; }
    public required string BillingType { get; set; }
    public decimal? UnitPriceOverrideExcludingVat { get; set; }
    public decimal? IncludedQuantityOverride { get; set; }
    public required string DiscountType { get; set; }
    public decimal? DiscountValue { get; set; }
    public DateTime StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public bool IsActive { get; set; }
}

public sealed class ContractResponse
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string ContractNumber { get; set; }
    public required string Status { get; set; }
    public DateTime StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public required string BillingCycle { get; set; }
    public int BillingAnchorDay { get; set; }
    public Guid RateCardId { get; set; }
    public int PaymentTermsDays { get; set; }
    public int GraceDays { get; set; }
    public bool ProrationEnabled { get; set; }
    public string? NotesInternal { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<ContractLineItemResponse> LineItems { get; set; } = new();
}

// ---- Billing periods / Invoices ----

public sealed class GenerateBillingPeriodsRequest
{
    public Guid? ContractId { get; set; }
}

public sealed class BillingPeriodResponse
{
    public Guid Id { get; set; }
    public Guid CustomerContractId { get; set; }
    public DateTime PeriodStartUtc { get; set; }
    public DateTime PeriodEndUtc { get; set; }
    public required string Status { get; set; }
    public DateTime? CalculatedAtUtc { get; set; }
    public DateTime? FinalizedAtUtc { get; set; }
}

public sealed class InvoiceLineItemResponse
{
    public Guid Id { get; set; }
    public required string LineType { get; set; }
    public required string ProductCode { get; set; }
    public required string Description { get; set; }
    public decimal Quantity { get; set; }
    public required string Unit { get; set; }
    public decimal UnitPriceExcludingVat { get; set; }
    public decimal LineAmountExcludingVat { get; set; }
    public decimal VatRate { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }
    public DateTime? UsagePeriodStartUtc { get; set; }
    public DateTime? UsagePeriodEndUtc { get; set; }
    public string? SourceReferenceType { get; set; }
    public string? SourceReferenceId { get; set; }
    public required string RateCardVersion { get; set; }
}

public sealed class InvoiceResponse
{
    public Guid Id { get; set; }
    public required string InvoiceNumber { get; set; }
    public Guid TenantId { get; set; }
    public Guid CustomerContractId { get; set; }
    public Guid BillingPeriodId { get; set; }
    public required string Status { get; set; }
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public required string Currency { get; set; }
    public decimal SubtotalExcludingVat { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal OutstandingAmount { get; set; }
    public DateTime? IssuedAtUtc { get; set; }
    public List<InvoiceLineItemResponse>? LineItems { get; set; }
}

public sealed class VoidInvoiceRequest
{
    public required string Reason { get; set; }
}

public sealed class RecordPaymentRequest
{
    public required string PaymentMethod { get; set; }
    public decimal Amount { get; set; }
    public DateTime? PaidAtUtc { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? NotesInternal { get; set; }
}

public sealed class PaymentRecordResponse
{
    public Guid Id { get; set; }
    public Guid InvoiceId { get; set; }
    public required string PaymentMethod { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidAtUtc { get; set; }
    public string? ReferenceNumber { get; set; }
    public required string RecordedByAdminId { get; set; }
}

public sealed class AddAdjustmentRequest
{
    public Guid? InvoiceId { get; set; }
    public required string AdjustmentType { get; set; }
    public decimal AmountExcludingVat { get; set; }
    public decimal VatRate { get; set; } = 0.10m;
    public required string ReasonCode { get; set; }
    public required string ReasonDescription { get; set; }
}

public sealed class BillingAdjustmentResponse
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? InvoiceId { get; set; }
    public required string AdjustmentType { get; set; }
    public decimal AmountExcludingVat { get; set; }
    public decimal VatRate { get; set; }
    public required string ReasonCode { get; set; }
    public required string ReasonDescription { get; set; }
    public required string ApprovedByAdminId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

// ---- 대시보드/집계 ----

public sealed class ReceivableItem
{
    public Guid TenantId { get; set; }
    public required string TenantName { get; set; }
    public decimal OutstandingAmount { get; set; }
    public int InvoiceCount { get; set; }
}

public sealed class BillingSummaryResponse
{
    public int ActiveContractCount { get; set; }
    public decimal MonthlyRecurringRevenueEstimate { get; set; }
    public decimal ThisMonthSubscriptionRevenue { get; set; }
    public decimal ThisMonthUsageRevenue { get; set; }
    public int DraftInvoiceCount { get; set; }
    public int OverdueInvoiceCount { get; set; }
    public decimal TotalOutstandingAmount { get; set; }
    public int ContractsGraceEndingSoonCount { get; set; }
}

public sealed class RevenueByProductItem
{
    public required string ProductCode { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }
    public int LineCount { get; set; }
}

public sealed class UsageCostSummaryItem
{
    public required string ProductCode { get; set; }
    public decimal TotalQuantity { get; set; }
    public decimal TotalAmountIncludingVat { get; set; }
}
