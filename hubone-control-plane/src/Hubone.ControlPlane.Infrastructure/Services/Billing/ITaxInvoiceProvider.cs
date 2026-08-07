using Hubone.ControlPlane.Domain.Billing;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

public enum TaxInvoiceIssueStatus
{
    NotSupported,
    Issued,
    Failed
}

public sealed record TaxInvoiceResult(TaxInvoiceIssueStatus Status, string? ExternalDocumentId, string? Message);

/// <summary>
/// 향후 전자세금계산서 연동을 위한 adapter 인터페이스. 이번 단계는 구현체를 등록하지 않는다
/// (확장 지점만 남겨둔다) — 이 시스템은 전자세금계산서 발행 시스템이 아니다.
/// </summary>
public interface ITaxInvoiceProvider
{
    Task<TaxInvoiceResult> IssueAsync(Invoice invoice, CancellationToken ct = default);
}
