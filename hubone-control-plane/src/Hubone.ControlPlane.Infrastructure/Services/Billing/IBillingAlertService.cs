using Hubone.ControlPlane.Domain;

namespace Hubone.ControlPlane.Infrastructure.Services.Billing;

/// <summary>
/// UsageAlertService/SupportAlertService와 동일한 패턴. 이 알림이 발생해도 entitlement는 절대
/// 자동으로 바뀌지 않는다 — 운영자가 IContractService의 restrict 메서드를 호출해야만 반영된다.
/// </summary>
public interface IBillingAlertService
{
    /// <summary>동일 (TenantId, AlertType, DedupeKey) 조합은 한 번만 발송한다.</summary>
    Task RaiseAsync(
        BillingAlertType type, BillingAlertSeverity severity, Guid tenantId,
        Guid? contractId, Guid? invoiceId, string dedupeKey, string message, CancellationToken ct = default);
}
