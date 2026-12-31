using Hubone.ControlPlane.Api.Auth;
using Hubone.ControlPlane.Api.Dto;
using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// 릴리스 발행 관리. 운영자가 artifact를 직접 DB에 넣지 않는다 — 이 API가 storage 업로드,
/// SHA-256 계산, manifest 생성, 서명을 전부 서버에서 처리한다(private key는 여기서만 쓰인다).
/// </summary>
[ApiController]
[Route("api/admin/releases")]
[Authorize(AuthenticationSchemes = AdminApiKeyAuthenticationHandler.SchemeName)]
public class AdminReleasesController : ControllerBase
{
    private readonly ControlPlaneDbContext _db;
    private readonly IReleaseService _releaseService;
    private readonly ChartAppReleaseService _chartReleaseService;

    public AdminReleasesController(ControlPlaneDbContext db, IReleaseService releaseService, ChartAppReleaseService chartReleaseService)
    {
        _db = db;
        _releaseService = releaseService;
        _chartReleaseService = chartReleaseService;
    }

    [HttpPost("hubone-chart")]
    [RequestSizeLimit(2_000_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 1_100_000_000)]
    public async Task<ActionResult<SoftwareReleaseResponse>> CreateChartAppRelease([FromForm] CreateChartAppReleaseFormRequest request, CancellationToken ct)
    {
        if (request.Manifest.Length > 64 * 1024) return BadRequest(new { message = "manifest must be at most 64KB." });
        if (request.Signature.Length is < 1 or > 1024) return BadRequest(new { message = "signature must be between 1 byte and 1KB." });
        if (!Enum.TryParse<ReleaseChannel>(request.Channel, true, out var channel)) return BadRequest(new { message = "channel must be Beta or Stable." });
        try
        {
            await using var manifestStream = request.Manifest.OpenReadStream();
            await using var signatureStream = request.Signature.OpenReadStream();
            using var manifest = new MemoryStream();
            using var signature = new MemoryStream();
            await manifestStream.CopyToAsync(manifest, ct);
            await signatureStream.CopyToAsync(signature, ct);
            await using var artifact = request.Artifact.OpenReadStream();
            var release = await _chartReleaseService.CreateAsync(manifest.ToArray(), signature.ToArray(), artifact, channel, AdminActorId(), ct);
            return CreatedAtAction(nameof(GetRelease), new { releaseId = release.Id }, MapRelease(release));
        }
        catch (ReleaseVersionAlreadyExistsException ex) { return Conflict(new { message = ex.Message }); }
        catch (ChartAppManifestException ex) { return UnprocessableEntity(new { message = ex.Message }); }
        catch (System.Text.Json.JsonException) { return UnprocessableEntity(new { message = "manifest is not valid JSON." }); }
    }

    [HttpPost]
    [RequestSizeLimit(2_000_000_000)] // 2GB — 대용량 릴리스 아티팩트 허용
    [RequestFormLimits(MultipartBodyLengthLimit = 1_100_000_000)]
    public async Task<ActionResult<SoftwareReleaseResponse>> CreateDraft([FromForm] CreateReleaseFormRequest request, CancellationToken ct)
    {
        if (string.Equals(request.Product, ChartAppReleaseService.Product, StringComparison.OrdinalIgnoreCase))
            return UnprocessableEntity(new { message = "HuboneChart releases must include their original manifest and signature." });
        if (!Enum.TryParse<ReleaseChannel>(request.Channel, ignoreCase: true, out var channel))
        {
            return BadRequest(new { message = "channel must be Beta or Stable." });
        }

        var endpoints = string.IsNullOrWhiteSpace(request.HealthCheckRequiredEndpoints)
            ? new List<string> { "/healthz", "/readyz" }
            : request.HealthCheckRequiredEndpoints.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        try
        {
            await using var stream = request.Artifact.OpenReadStream();
            var release = await _releaseService.CreateDraftAsync(new CreateReleaseRequest(
                request.Product, request.Version, channel, request.ReleaseNotes, request.MinimumSupportedVersion,
                request.MinimumDatabaseSchemaVersion, request.MaximumDatabaseSchemaVersion, request.RollbackCompatible,
                request.HealthCheckTimeoutSeconds, endpoints, AdminActorId()), stream, ct);

            return CreatedAtAction(nameof(GetRelease), new { releaseId = release.Id }, MapRelease(release));
        }
        catch (ReleaseVersionAlreadyExistsException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost("{releaseId:guid}/publish")]
    public async Task<ActionResult<SoftwareReleaseResponse>> Publish(Guid releaseId, CancellationToken ct)
    {
        try
        {
            var release = await _releaseService.PublishAsync(releaseId, AdminActorId(), ct);
            return Ok(MapRelease(release));
        }
        catch (ReleaseNotFoundException)
        {
            return NotFound();
        }
        catch (ReleaseInvalidStateException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (ReleaseArtifactVerificationFailedException ex)
        {
            return UnprocessableEntity(new { message = ex.Message });
        }
    }

    [HttpPost("{releaseId:guid}/withdraw")]
    public async Task<ActionResult<SoftwareReleaseResponse>> Withdraw(Guid releaseId, CancellationToken ct)
    {
        try
        {
            var release = await _releaseService.WithdrawAsync(releaseId, AdminActorId(), ct);
            return Ok(MapRelease(release));
        }
        catch (ReleaseNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpGet]
    public async Task<ActionResult<List<SoftwareReleaseResponse>>> ListReleases(
        [FromQuery] string? product, [FromQuery] string? channel, [FromQuery] string? status, CancellationToken ct)
    {
        var query = _db.SoftwareReleases.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(product))
        {
            query = query.Where(r => r.Product == product);
        }
        if (!string.IsNullOrEmpty(channel) && Enum.TryParse<ReleaseChannel>(channel, true, out var ch))
        {
            query = query.Where(r => r.Channel == ch);
        }
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<ReleaseStatus>(status, true, out var st))
        {
            query = query.Where(r => r.Status == st);
        }

        var releases = await query.OrderByDescending(r => r.CreatedAtUtc).ToListAsync(ct);
        return Ok(releases.Select(MapRelease).ToList());
    }

    [HttpGet("{releaseId:guid}")]
    public async Task<ActionResult<SoftwareReleaseResponse>> GetRelease(Guid releaseId, CancellationToken ct)
    {
        var release = await _db.SoftwareReleases.AsNoTracking().FirstOrDefaultAsync(r => r.Id == releaseId, ct);
        return release is null ? NotFound() : Ok(MapRelease(release));
    }

    private string AdminActorId() => User.Identity?.Name ?? "admin";

    private static SoftwareReleaseResponse MapRelease(SoftwareRelease r) => new()
    {
        Id = r.Id,
        Product = r.Product,
        Version = r.Version,
        Channel = r.Channel.ToString(),
        Status = r.Status.ToString(),
        ReleaseNotes = r.ReleaseNotes,
        ArtifactSha256 = r.ArtifactSha256,
        ArtifactSizeBytes = r.ArtifactSizeBytes,
        MinimumSupportedVersion = r.MinimumSupportedVersion,
        IsRollbackCompatible = r.IsRollbackCompatible,
        MinimumDatabaseSchemaVersion = r.MinimumDatabaseSchemaVersion,
        MaximumDatabaseSchemaVersion = r.MaximumDatabaseSchemaVersion,
        PublishedAtUtc = r.PublishedAtUtc,
        CreatedAtUtc = r.CreatedAtUtc,
    };
}
