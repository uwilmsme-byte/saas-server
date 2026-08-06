namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>
/// Append-only 사용량 원장. 절대 수정/삭제하지 않는다 — 보정은 별도 ManualAdjustment 이벤트로 남긴다.
/// 환자명/전화번호/메시지원문/통화내용/인증정보는 어떤 필드에도 담기지 않는다(MetadataJson도 마찬가지).
/// </summary>
public class UsageEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Local Agent(또는 ManualAdjustment 발급자)가 생성하는 전역 유일 식별자. 중복 제거의 기준.</summary>
    public Guid EventId { get; set; }

    public Guid TenantId { get; set; }
    public Guid SiteId { get; set; }

    /// <summary>ManualAdjustment는 특정 Device에 귀속되지 않을 수 있어 nullable.</summary>
    public Guid? DeviceId { get; set; }

    public required string ServiceCode { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;

    public decimal Quantity { get; set; }
    public required string Unit { get; set; }

    public UsageEventStatus Status { get; set; } = UsageEventStatus.Pending;
    public UsageEventSource Source { get; set; } = UsageEventSource.LocalAgent;

    public Guid? CorrelationId { get; set; }
    public string MeteringVersion { get; set; } = "1.0";
    public string? RateCardVersion { get; set; }

    /// <summary>환자 데이터 절대 금지. 짧은 운영 메타데이터(예: 재시도 횟수)만 허용.</summary>
    public string? MetadataJson { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Status==Accepted일 때만 월별 집계(ConsumedQuantity)에 반영된다.</summary>
    public bool CountsTowardConsumption => Status == UsageEventStatus.Accepted;
}
