namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

/// <summary>estimated-next-bill 응답용 미리보기 — DB에 저장되지 않으며 "확정 아님"을 항상 함께 표시해야 한다.</summary>
public sealed class InvoicePreview
{
    public bool HasActiveContract { get; init; }
    public DateTime? PeriodStartUtc { get; init; }
    public DateTime? PeriodEndUtc { get; init; }
    public decimal SubtotalExcludingVat { get; init; }
    public decimal VatAmount { get; init; }
    public decimal TotalAmountIncludingVat { get; init; }
    public List<InvoicePreviewLine> Lines { get; init; } = new();
}

public sealed class InvoicePreviewLine
{
    public required string LineType { get; init; }
    public required string ProductCode { get; init; }
    public required string Description { get; init; }
    public decimal Quantity { get; init; }
    public required string Unit { get; init; }
    public decimal LineAmountExcludingVat { get; init; }
    public decimal VatAmount { get; init; }
    public decimal TotalAmountIncludingVat { get; init; }
}
