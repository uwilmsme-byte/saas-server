using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

public sealed class UpdateRingResponse
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
}

public sealed class CreateUpdateRingRequest
{
    public required string Name { get; set; }
    public string? Description { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>점진 배포 ring(Internal/Beta/Stable 등) 목록/생성. seed에 기본 3개가 이미 들어있다.</summary>
[ApiController]
[Route("api/admin/update-rings")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminUpdateRingsController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;

    public AdminUpdateRingsController(ControlPlaneDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<List<UpdateRingResponse>>> List(CancellationToken ct)
    {
        var rings = await _db.UpdateRings.AsNoTracking().OrderBy(r => r.SortOrder).ToListAsync(ct);
        return Ok(rings.Select(Map).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<UpdateRingResponse>> Create([FromBody] CreateUpdateRingRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new { message = "Name is required." });
        }

        var ring = new UpdateRing { Name = request.Name.Trim(), Description = request.Description, SortOrder = request.SortOrder };
        _db.UpdateRings.Add(ring);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(List), Map(ring));
    }

    private static UpdateRingResponse Map(UpdateRing r) => new()
    {
        Id = r.Id, Name = r.Name, Description = r.Description, SortOrder = r.SortOrder, IsActive = r.IsActive,
    };
}
