namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// Tenant와 HUBONE 운영자 간 계약. Activate 시 Subscription row가 함께 생성되어 기존 entitlement/grace
/// 파이프라인(EntitlementIssuer, EntitlementEvaluator)이 그대로 작동한다 — Subscription을 대체하지 않는다.
/// NotesInternal에는 환자정보나 결제수단 정보를 저장하지 않는다.
/// </summary>
public class CustomerContract
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public required string ContractNumber { get; set; }
    public ContractStatus Status { get; set; } = ContractStatus.Draft;
    public DateTime StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public BillingCycle BillingCycle { get; set; } = BillingCycle.Monthly;

    /// <summary>매 청구 주기가 시작하는 날짜(1~28만 허용 — 컨트롤러에서 검증, 월말 짧은 달은 계산 시점에 보정).</summary>
    public int BillingAnchorDay { get; set; } = 1;

    /// <summary>가격 소스 — 신규 PriceBook 대신 기존 RateCard를 확장해 사용한다(D1).</summary>
    public Guid RateCardId { get; set; }

    public int PaymentTermsDays { get; set; } = 15;

    /// <summary>구독 기능을 즉시 제한하지 않고 유지하는 미납 유예 일수. 실제 제한은 운영자 확인 후에만 반영된다.</summary>
    public int GraceDays { get; set; } = 14;

    /// <summary>월중 계약 시작/종료 시 일할계산 적용 여부. 스펙 본문의 "계약별 정책"을 담는 필드(원안에 누락되어 보강).</summary>
    public bool ProrationEnabled { get; set; } = true;

    /// <summary>환자정보/결제수단 정보 저장 금지.</summary>
    public string? NotesInternal { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public List<ContractLineItem> LineItems { get; set; } = new();
}
