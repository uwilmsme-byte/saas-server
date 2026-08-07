namespace Hubone.Shared.Billing;

/// <summary>
/// 초기 well-known 상품 코드(seed 기본값 + 오타 방지용). 실제 카탈로그는 DB(ProductCatalogItem)가
/// authoritative하다 — UsageServiceCodes와 동일한 원칙.
/// </summary>
public static class BillingProductCodes
{
    public const string BaseSubscription = "hubone.base.subscription";
    public const string InitialInstallation = "hubone.initial.installation";
}
