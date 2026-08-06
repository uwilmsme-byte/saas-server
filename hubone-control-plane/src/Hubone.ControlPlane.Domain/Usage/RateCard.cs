namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>
/// 가격표 버전. 이번 단계는 실제 청구/결제를 하지 않으며, 운영자 조회용 "추정 비용" 계산에만 쓰인다.
/// </summary>
public class RateCard
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Version { get; set; }
    public DateTime EffectiveFromUtc { get; set; }
    public DateTime? EffectiveToUtc { get; set; }
    public RateCardStatus Status { get; set; } = RateCardStatus.Draft;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public List<RateCardItem> Items { get; set; } = new();
}

public class RateCardItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RateCardId { get; set; }
    public required string ServiceCode { get; set; }
    public decimal UnitPrice { get; set; }
    public string Currency { get; set; } = "KRW";
    public decimal? MinimumBillableQuantity { get; set; }

    /// <summary>"None" | "RoundUp" | "RoundToNearest" 등 — 이번 단계는 단순 문자열로만 기록.</summary>
    public string RoundingRule { get; set; } = "RoundUp";

    public RateCard? RateCard { get; set; }
}
