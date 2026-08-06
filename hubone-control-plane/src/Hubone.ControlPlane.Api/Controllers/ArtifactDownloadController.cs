using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Infrastructure.Persistence;
using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// Presigned artifact 다운로드/업로드. 인증은 device credential/admin key가 아니라 짧은 유효기간의
/// 서명된 query string 자체다(실제 클라우드 스토리지의 presigned URL과 같은 성질) — 그래서 AllowAnonymous.
/// release artifact(3단계, download만) 와 진단 번들(4단계, upload+download) 이 이 storage를 공유한다.
/// </summary>
[ApiController]
[Route("api/devices/artifacts")]
[AllowAnonymous]
public class ArtifactDownloadController : ControllerBase
{
    private readonly IArtifactStorage _artifactStorage;
    private readonly ControlPlaneDbContext _db;
    private readonly ILogger<ArtifactDownloadController> _logger;

    public ArtifactDownloadController(IArtifactStorage artifactStorage, ControlPlaneDbContext db, ILogger<ArtifactDownloadController> logger)
    {
        _artifactStorage = artifactStorage;
        _db = db;
        _logger = logger;
    }

    [HttpGet("download")]
    public async Task<IActionResult> Download([FromQuery] string key, [FromQuery] long exp, [FromQuery] string sig, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(sig))
        {
            return BadRequest();
        }

        if (!_artifactStorage.TryValidateDownloadToken(key, exp, sig, out var reason))
        {
            _logger.LogWarning("Artifact download rejected for key {Key}: {Reason}", key, reason);
            return Unauthorized(new { errorCode = "ARTIFACT_URL_INVALID", reason });
        }

        // 진단 번들 키(diagnostics/...)는 다운로드 "시도" 자체를 접근 로그에 남긴다(발급과는 별개의 감사 기록).
        if (key.StartsWith("diagnostics/", StringComparison.Ordinal))
        {
            var bundle = await _db.DiagnosticBundles.FirstOrDefaultAsync(b => b.StorageObjectKey == key, ct);
            if (bundle is not null)
            {
                if (bundle.Status != DiagnosticBundleStatus.Available)
                {
                    // 삭제/만료된 번들은 유효한 서명이 있어도 재발급하지 않는다.
                    return NotFound(new { errorCode = "BUNDLE_UNAVAILABLE" });
                }

                _db.DiagnosticBundleAccessLogs.Add(new DiagnosticBundleAccessLog
                {
                    DiagnosticBundleId = bundle.Id,
                    ActorType = ActorType.Admin,
                    ActorId = "presigned-url",
                    Action = DiagnosticAccessAction.Downloaded,
                });
                await _db.SaveChangesAsync(ct);
            }
        }

        var stream = _artifactStorage.OpenRead(key);
        return File(stream, "application/octet-stream", enableRangeProcessing: true);
    }

    /// <summary>Local Agent가 진단 번들을 업로드하는 presigned 엔드포인트. request body가 그대로 저장된다.</summary>
    [HttpPut("upload")]
    [RequestSizeLimit(200 * 1024 * 1024)]
    public async Task<IActionResult> Upload([FromQuery] string key, [FromQuery] long exp, [FromQuery] string sig, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(sig))
        {
            return BadRequest();
        }

        if (!_artifactStorage.TryValidateUploadToken(key, exp, sig, out var reason))
        {
            _logger.LogWarning("Artifact upload rejected for key {Key}: {Reason}", key, reason);
            return Unauthorized(new { errorCode = "ARTIFACT_URL_INVALID", reason });
        }

        await _artifactStorage.SaveByKeyAsync(key, Request.Body, ct);
        return NoContent();
    }
}
