using Hubone.Shared.Usage;

namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>
/// 유료 기능의 "사용 전 판단"과 이후 실사용 결과 추적을 위한 레코드.
/// UsageEvent(확정 원장)와는 분리된다 — authorization은 승인/거부 판단 기록이고,
/// 실제 확정 소비량은 완료 보고(complete) 이후 별도 UsageEvent로 남는다.
/// </summary>
public class UsageAuthorization
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AuthorizationId { get; set; } = Guid.NewGuid();

    public Guid TenantId { get; set; }
    public Guid DeviceId { get; set; }
    public required string ServiceCode { get; set; }

    public decimal RequestedQuantity { get; set; }
    public decimal ApprovedQuantity { get; set; }

    public UsageAuthorizationDecision Decision { get; set; }
    public string? ReasonCode { get; set; }
    public bool IsOfflineDecision { get; set; }

    public Guid? CorrelationId { get; set; }
    public DateTime ExpiresAtUtc { get; set; }

    /// <summary>완료 보고(complete/cancel)가 들어오면 채워진다. null이면 아직 결과 미확정.</summary>
    public DateTime? CompletedAtUtc { get; set; }
    public Guid? ResultingUsageEventId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
