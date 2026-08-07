using Hubone.ControlPlane.Domain.Billing;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

/// <summary>
/// 계약 상태 전이 + Subscription/FeatureEntitlement 연동(D3). 계약 자체의 CRUD(생성/목록/조회/수정)는
/// RateCard 컨트롤러 패턴처럼 컨트롤러가 직접 처리하고, 이 서비스는 "다른 도메인(Subscription,
/// FeatureEntitlement)에 영향을 주는 상태 전이"만 담당한다.
/// </summary>
public interface IContractService
{
    /// <summary>Draft → Active. 기존 AdminController.AssignSubscription과 동일하게 새 Subscription row를 만든다.</summary>
    Task<CustomerContract> ActivateAsync(Guid contractId, string actorId, CancellationToken ct = default);

    /// <summary>Active/Suspended → Ended. Subscription.EndsAtUtc를 즉시 갱신한다(계약 종료는 즉시 반영 허용).</summary>
    Task<CustomerContract> EndAsync(Guid contractId, string actorId, CancellationToken ct = default);

    /// <summary>Draft/Active/Suspended → Cancelled. EndAsync와 동일하게 즉시 Subscription을 종료한다.</summary>
    Task<CustomerContract> CancelAsync(Guid contractId, string actorId, CancellationToken ct = default);

    /// <summary>
    /// 미납/grace 종료로 인한 구독 기능 제한을 실제로 반영한다. core.local_operations는 대상에서 제외된다.
    /// BillingWorker는 이 메서드를 호출하지 않는다 — 오직 운영자가 API를 통해 명시적으로 호출해야 한다.
    /// </summary>
    Task RestrictSubscriptionFeaturesAsync(Guid contractId, string actorId, CancellationToken ct = default);

    /// <summary>RestrictSubscriptionFeaturesAsync로 걸린 제한을 되돌린다.</summary>
    Task RestoreSubscriptionFeaturesAsync(Guid contractId, string actorId, CancellationToken ct = default);
}
