namespace Hubone.ControlPlane.Api.Dto;

public sealed class PlanResponse
{
    public Guid Id { get; set; }
    public required string PlanCode { get; set; }
    public required string DisplayName { get; set; }
    public required string BillingType { get; set; }
    public decimal? MonthlyPriceKrw { get; set; }
    public int? DemoDurationDays { get; set; }
    public required string Status { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class CreatePlanRequest
{
    public required string PlanCode { get; set; }
    public required string DisplayName { get; set; }
    public string? BillingType { get; set; }
    public decimal? MonthlyPriceKrw { get; set; }
    public int? DemoDurationDays { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
}

public sealed class UpdatePlanRequest
{
    public required string DisplayName { get; set; }
    public decimal? MonthlyPriceKrw { get; set; }
    public int? DemoDurationDays { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// 병원(Tenant)에 플랜을 배정/변경한다. TimeLimitedDemo 플랜을 배정하면 Plan.DemoDurationDays로
/// EndsAtUtc를 서버가 자동 계산한다 — 클라이언트가 직접 만료일을 계산해서 보낼 필요가 없다(실수 방지).
/// </summary>
public sealed class AssignTenantSubscriptionRequest
{
    public required string PlanCode { get; set; }
}

public sealed class SubscriptionResponse
{
    public Guid Id { get; set; }
    public required string PlanCode { get; set; }
    public required string Status { get; set; }
    public DateTime StartsAtUtc { get; set; }
    public DateTime? EndsAtUtc { get; set; }
    public DateTime? GraceEndsAtUtc { get; set; }
}
