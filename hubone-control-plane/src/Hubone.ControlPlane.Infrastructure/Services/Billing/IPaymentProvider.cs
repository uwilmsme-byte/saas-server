namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

public enum PaymentInitiationStatus
{
    NotSupported,
    Pending,
    Succeeded,
    Failed
}

public sealed record PaymentInitiationResult(PaymentInitiationStatus Status, string? ProviderReference, string? Message);

public enum PaymentStatus
{
    Unpaid,
    PartiallyPaid,
    Paid,
    Unknown
}

public sealed record PaymentStatusResult(PaymentStatus Status, decimal PaidAmount, decimal OutstandingAmount);

public sealed class PaymentRequest
{
    public required Guid InvoiceId { get; init; }
    public decimal AmountIncludingVat { get; init; }
    public string Currency { get; init; } = "KRW";
}

/// <summary>
/// 향후 실제 PG 자동결제 연동을 위한 adapter 인터페이스. 이번 단계는 ManualPaymentProvider만
/// 구현한다 — 실제 카드/계좌이체 자동 수금은 하지 않는다.
/// </summary>
public interface IPaymentProvider
{
    Task<PaymentInitiationResult> CreatePaymentAsync(PaymentRequest request, CancellationToken ct = default);

    /// <summary>providerReference는 provider마다 의미가 다르다 — ManualPaymentProvider는 Invoice.Id 문자열을 그대로 쓴다.</summary>
    Task<PaymentStatusResult> GetPaymentStatusAsync(string providerReference, CancellationToken ct = default);
}
