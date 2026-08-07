using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

/// <summary>
/// 실제 PG 연동 전 유일한 구현체. 자동결제를 하지 않으며, 운영자가 PaymentRecord를 직접 기록하면
/// 그 합계와 Invoice 금액을 비교해 Paid/PartiallyPaid 여부만 판단한다. 카드/계좌번호 등은 다루지 않는다.
/// </summary>
public sealed class ManualPaymentProvider : IPaymentProvider
{
    private readonly ControlPlaneDbContext _db;

    public ManualPaymentProvider(ControlPlaneDbContext db) => _db = db;

    public Task<PaymentInitiationResult> CreatePaymentAsync(PaymentRequest request, CancellationToken ct = default)
        => Task.FromResult(new PaymentInitiationResult(
            PaymentInitiationStatus.NotSupported,
            ProviderReference: null,
            Message: "자동결제는 지원하지 않습니다. 운영자가 입금 확인 후 PaymentRecord를 직접 기록해야 합니다."));

    public async Task<PaymentStatusResult> GetPaymentStatusAsync(string providerReference, CancellationToken ct = default)
    {
        if (!Guid.TryParse(providerReference, out var invoiceId))
        {
            return new PaymentStatusResult(PaymentStatus.Unknown, 0m, 0m);
        }

        var invoice = await _db.Invoices.AsNoTracking()
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return new PaymentStatusResult(PaymentStatus.Unknown, 0m, 0m);
        }

        var paid = invoice.Payments.Sum(p => p.Amount);
        var outstanding = Math.Max(0m, invoice.TotalAmountIncludingVat - paid);
        var status = paid <= 0m
            ? PaymentStatus.Unpaid
            : paid >= invoice.TotalAmountIncludingVat ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid;

        return new PaymentStatusResult(status, paid, outstanding);
    }
}
