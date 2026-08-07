namespace Hubone.ControlPlane.Api.Dto;

// ── 서비스 카탈로그 ("무엇을 계량할 것인가") ──

public sealed class UsageCatalogEntryResponse
{
    public Guid Id { get; set; }
    public required string ServiceCode { get; set; }
    public required string DisplayName { get; set; }
    public required string Unit { get; set; }
    public bool IsMetered { get; set; }
    public bool DefaultEnabled { get; set; }
    public bool SupportsOfflineAllowance { get; set; }
    public string? RequiredFeatureCode { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class CreateUsageCatalogEntryRequest
{
    public required string ServiceCode { get; set; }
    public required string DisplayName { get; set; }
    public required string Unit { get; set; }
    public bool IsMetered { get; set; } = true;
    public bool DefaultEnabled { get; set; } = true;
    public bool SupportsOfflineAllowance { get; set; }
    public string? RequiredFeatureCode { get; set; }
}

public sealed class UpdateUsageCatalogEntryRequest
{
    public required string DisplayName { get; set; }
    public required string Unit { get; set; }
    public bool IsMetered { get; set; }
    public bool DefaultEnabled { get; set; }
    public bool SupportsOfflineAllowance { get; set; }
    public string? RequiredFeatureCode { get; set; }
}

// ── 플랜 기본 포함량 ("얼마나 포함되는가, 플랜 단위 기본값") ──

public sealed class UsagePlanAllowanceResponse
{
    public Guid Id { get; set; }
    public required string PlanCode { get; set; }
    public required string ServiceCode { get; set; }
    public decimal IncludedQuantity { get; set; }
    public decimal? HardLimitQuantity { get; set; }
    public bool OverageAllowed { get; set; }
    public decimal OfflineEmergencyAllowance { get; set; }
}

public sealed class UpsertUsagePlanAllowanceRequest
{
    public decimal IncludedQuantity { get; set; }
    public decimal? HardLimitQuantity { get; set; }
    public bool OverageAllowed { get; set; }
    public decimal OfflineEmergencyAllowance { get; set; }
}

// ── Rate Card ("단가 얼마 — 추정 비용 표시용, 실제 청구 아님") ──

public sealed class RateCardItemInput
{
    /// <summary>종량 서비스일 때만 채움(ProductCode와 정확히 하나만).</summary>
    public string? ServiceCode { get; set; }

    /// <summary>구독/일회성 상품일 때만 채움(ServiceCode와 정확히 하나만).</summary>
    public string? ProductCode { get; set; }

    public decimal UnitPrice { get; set; }
    public string Currency { get; set; } = "KRW";
    public decimal? MinimumBillableQuantity { get; set; }
    public string RoundingRule { get; set; } = "RoundUp";
    public decimal VatRate { get; set; } = 0.10m;
    public string BillingUnit { get; set; } = "Each";
    public decimal? IncludedQuantity { get; set; }
    public decimal? OverageUnitPrice { get; set; }
}

public sealed class CreateRateCardRequest
{
    public required string Version { get; set; }
    public DateTime? EffectiveFromUtc { get; set; }
    public required List<RateCardItemInput> Items { get; set; }
}

public sealed class RateCardItemResponse
{
    public Guid Id { get; set; }
    public string? ServiceCode { get; set; }
    public string? ProductCode { get; set; }
    public decimal UnitPrice { get; set; }
    public required string Currency { get; set; }
    public decimal? MinimumBillableQuantity { get; set; }
    public required string RoundingRule { get; set; }
    public decimal VatRate { get; set; }
    public required string BillingUnit { get; set; }
    public decimal? IncludedQuantity { get; set; }
    public decimal? OverageUnitPrice { get; set; }
}

public sealed class RateCardResponse
{
    public Guid Id { get; set; }
    public required string Version { get; set; }
    public DateTime EffectiveFromUtc { get; set; }
    public DateTime? EffectiveToUtc { get; set; }
    public required string Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public List<RateCardItemResponse> Items { get; set; } = new();
}
