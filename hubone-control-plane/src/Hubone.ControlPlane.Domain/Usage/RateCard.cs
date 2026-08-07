namespace Hubone.ControlPlane.Domain.Usage;

/// <summary>
/// 가격표 버전. 5단계부터 실제 청구(Invoice/InvoiceLineItem) 계산의 유일한 가격 소스로 쓰인다
/// (별도 PriceBook 엔티티를 만들지 않고 이 엔티티를 확장했다 — Version/Status/EffectiveFrom-ToUtc가
/// 요구되는 버전형 가격표 구조와 이미 동일했기 때문).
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

/// <summary>
/// 가격표 한 줄. ServiceCode(종량 서비스) 또는 ProductCode(구독/일회성 상품) 중 정확히 하나만 채운다.
/// </summary>
public class RateCardItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RateCardId { get; set; }

    /// <summary>종량 서비스일 때만 채움 — UsageServiceCatalog.ServiceCode 참조(느슨한 연결, FK 강제 없음).</summary>
    public string? ServiceCode { get; set; }

    /// <summary>구독/일회성 상품일 때만 채움 — ProductCatalogItem.ProductCode 참조(느슨한 연결, FK 강제 없음).</summary>
    public string? ProductCode { get; set; }

    /// <summary>공급가(VAT 제외) 단가. 예전 이름은 UnitPrice — 5단계에서 리네임(컬럼 데이터는 보존).</summary>
    public decimal UnitPriceExcludingVat { get; set; }

    public string Currency { get; set; } = "KRW";
    public decimal? MinimumBillableQuantity { get; set; }

    /// <summary>"None" | "RoundUp" | "RoundDown" | "RoundToNearest" — Hubone.Shared.Billing.RoundingPolicy가 실제로 적용한다.</summary>
    public string RoundingRule { get; set; } = "RoundUp";

    public decimal VatRate { get; set; } = 0.10m;
    public Domain.BillingUnit BillingUnit { get; set; } = Domain.BillingUnit.Each;

    /// <summary>종량 상품의 월 포함량(초과분만 과금). 구독/일회성 상품에는 보통 null.</summary>
    public decimal? IncludedQuantity { get; set; }

    /// <summary>초과 사용 단가. null이면 UnitPriceExcludingVat을 그대로 초과단가로 사용.</summary>
    public decimal? OverageUnitPriceExcludingVat { get; set; }

    public RateCard? RateCard { get; set; }
}
