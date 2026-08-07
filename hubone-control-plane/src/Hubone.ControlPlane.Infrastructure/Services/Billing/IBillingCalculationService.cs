using Hubone.ControlPlane.Domain.Billing;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

public interface IBillingCalculationService
{
    /// <summary>
    /// contractId가 주어지면 그 계약만, 없으면 모든 Active 계약을 대상으로 "이미 끝난" 청구 주기를
    /// 찾아 BillingPeriod를 만들고 즉시 Draft Invoice까지 계산한다. 밀린 주기가 여러 개면 한 번의
    /// 호출에서 순차적으로 전부 만든다. (CustomerContractId, PeriodStartUtc) unique index가
    /// 동일 계약·동일 기간 중복 생성을 DB 레벨에서 최종 방어한다.
    /// </summary>
    Task<List<BillingPeriod>> GeneratePeriodsAsync(Guid? contractId, DateTime nowUtc, CancellationToken ct = default);

    /// <summary>
    /// BillingPeriod.Status가 Open/Draft일 때만 호출 가능(그 외는 BillingConflictException).
    /// 기존 Draft Invoice가 있으면 라인을 전부 지우고 다시 계산한다(항상 full rebuild).
    /// </summary>
    Task<Invoice> CalculateDraftInvoiceAsync(Guid billingPeriodId, CancellationToken ct = default);

    /// <summary>진행 중인 기간에 대한 예상 청구액 — 아무것도 저장하지 않는다.</summary>
    Task<InvoicePreview> PreviewNextInvoiceAsync(Guid tenantId, DateTime nowUtc, CancellationToken ct = default);
}
