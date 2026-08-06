using Hubone.ControlPlane.Infrastructure.Services.Updates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hubone.ControlPlane.Api.Controllers;

/// <summary>
/// Presigned artifact 다운로드. 인증은 device credential이 아니라 짧은 유효기간의 서명된
/// query string 자체다(실제 클라우드 스토리지의 presigned URL과 같은 성질) — 그래서 AllowAnonymous.
/// </summary>
[ApiController]
[Route("api/devices/artifacts")]
[AllowAnonymous]
public class ArtifactDownloadController : ControllerBase
{
    private readonly IArtifactStorage _artifactStorage;
    private readonly ILogger<ArtifactDownloadController> _logger;

    public ArtifactDownloadController(IArtifactStorage artifactStorage, ILogger<ArtifactDownloadController> logger)
    {
        _artifactStorage = artifactStorage;
        _logger = logger;
    }

    [HttpGet("download")]
    public IActionResult Download([FromQuery] string key, [FromQuery] long exp, [FromQuery] string sig)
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

        var stream = _artifactStorage.OpenRead(key);
        return File(stream, "application/octet-stream", enableRangeProcessing: true);
    }
}
