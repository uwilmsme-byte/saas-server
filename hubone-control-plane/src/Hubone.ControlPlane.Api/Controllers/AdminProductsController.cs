using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services;
using Hubone.Shared.Entitlements;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 판매 가능 상품(일회성/정기구독/종량) 카탈로그 관리. 실제 가격은 여기서 정하지 않는다 —
/// 가격은 <see cref="AdminRateCardsController"/>(확장된 RateCard)가 ProductCode/ServiceCode로
/// 참조해서 정한다. ProductCode/ProductType/BillingUnit은 RateCardItem/ContractLineItem이
/// 참조할 수 있으므로 생성 후 불변으로 취급한다 — 바뀌어야 하면 새 상품을 만든다.
/// </summary>
[ApiController]
[Route("api/admin/products")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminProductsController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IAuditLogService _auditLog;

    public AdminProductsController(ControlPlaneDbContext db, IAuditLogService auditLog)
    {
        _db = db;
        _auditLog = auditLog;
    }

    [HttpGet]
    public async Task<ActionResult<List<ProductResponse>>> List([FromQuery] bool? activeOnly, CancellationToken ct)
    {
        var query = _db.ProductCatalogItems.AsNoTracking().AsQueryable();
        if (activeOnly == true)
        {
            query = query.Where(p => p.IsActive);
        }
        var items = await query.OrderBy(p => p.ProductCode).ToListAsync(ct);
        return Ok(items.Select(Map).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductResponse>> Get(Guid id, CancellationToken ct)
    {
        var item = await _db.ProductCatalogItems.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return item is null ? NotFound() : Ok(Map(item));
    }

    [HttpPost]
    public async Task<ActionResult<ProductResponse>> Create([FromBody] CreateProductRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ProductCode) || string.IsNullOrWhiteSpace(request.DisplayName))
        {
            return BadRequest(new { errorCode = "MISSING_REQUIRED_FIELD" });
        }
        if (!Enum.TryParse<ProductType>(request.ProductType, true, out var productType))
        {
            return BadRequest(new { errorCode = "INVALID_PRODUCT_TYPE" });
        }
        if (!Enum.TryParse<Domain.BillingUnit>(request.BillingUnit, true, out var billingUnit))
        {
            return BadRequest(new { errorCode = "INVALID_BILLING_UNIT" });
        }
        if (await _db.ProductCatalogItems.AnyAsync(p => p.ProductCode == request.ProductCode, ct))
        {
            return Conflict(new { errorCode = "PRODUCT_CODE_ALREADY_EXISTS" });
        }
        if (!string.IsNullOrWhiteSpace(request.ServiceCode)
            && !await _db.UsageServiceCatalogs.AnyAsync(c => c.ServiceCode == request.ServiceCode, ct))
        {
            return BadRequest(new { errorCode = "UNKNOWN_SERVICE_CODE" });
        }
        if (!string.IsNullOrWhiteSpace(request.DefaultFeatureCodesJson))
        {
            var invalidCodes = ParseFeatureCodes(request.DefaultFeatureCodesJson).Except(FeatureCodes.All).ToList();
            if (invalidCodes.Count > 0)
            {
                return BadRequest(new { errorCode = "UNKNOWN_FEATURE_CODE", codes = invalidCodes });
            }
        }

        var product = new ProductCatalogItem
        {
            ProductCode = request.ProductCode.Trim(),
            DisplayName = request.DisplayName.Trim(),
            ProductType = productType,
            BillingUnit = billingUnit,
            ServiceCode = string.IsNullOrWhiteSpace(request.ServiceCode) ? null : request.ServiceCode.Trim(),
            DefaultFeatureCodesJson = request.DefaultFeatureCodesJson,
        };
        _db.ProductCatalogItems.Add(product);
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.ProductCreated,
            "ProductCatalogItem", product.Id.ToString(), ct: ct);

        return CreatedAtAction(nameof(Get), new { id = product.Id }, Map(product));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ProductResponse>> Update(Guid id, [FromBody] UpdateProductRequest request, CancellationToken ct)
    {
        var product = await _db.ProductCatalogItems.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product is null) return NotFound();
        if (string.IsNullOrWhiteSpace(request.DisplayName)) return BadRequest(new { errorCode = "MISSING_REQUIRED_FIELD" });

        product.DisplayName = request.DisplayName.Trim();
        product.IsActive = request.IsActive;
        product.DefaultFeatureCodesJson = request.DefaultFeatureCodesJson;
        product.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditLog.LogAsync(ActorType.Admin, AdminActorId(), AuditActions.ProductUpdated,
            "ProductCatalogItem", product.Id.ToString(), ct: ct);

        return Ok(Map(product));
    }

    private static IEnumerable<string> ParseFeatureCodes(string json)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        }
        catch (System.Text.Json.JsonException)
        {
            return new List<string>();
        }
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static ProductResponse Map(ProductCatalogItem p) => new()
    {
        Id = p.Id,
        ProductCode = p.ProductCode,
        DisplayName = p.DisplayName,
        ProductType = p.ProductType.ToString(),
        BillingUnit = p.BillingUnit.ToString(),
        ServiceCode = p.ServiceCode,
        DefaultFeatureCodesJson = p.DefaultFeatureCodesJson,
        IsActive = p.IsActive,
        CreatedAtUtc = p.CreatedAtUtc,
        UpdatedAtUtc = p.UpdatedAtUtc,
    };
}
