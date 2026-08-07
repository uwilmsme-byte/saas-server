namespace Hubone.ControlPlane.Domain.Billing;

/// <summary>
/// 판매 가능한 상품(일회성/정기구독/종량) 정의. UsageServiceCatalog와는 느슨하게만 연결된다
/// (ServiceCode가 있으면 종량 상품, FK 강제 없음 — usage 파이프라인은 이 엔티티를 몰라도 그대로 동작한다).
/// </summary>
public class ProductCatalogItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string ProductCode { get; set; }
    public required string DisplayName { get; set; }
    public ProductType ProductType { get; set; }
    public BillingUnit BillingUnit { get; set; }

    /// <summary>Metered 상품일 때 UsageServiceCatalog.ServiceCode를 가리킴(느슨한 연결).</summary>
    public string? ServiceCode { get; set; }

    /// <summary>이 상품이 계약에 활성화될 때 함께 부여할 FeatureCode 목록(JSON 배열 문자열).</summary>
    public string? DefaultFeatureCodesJson { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
