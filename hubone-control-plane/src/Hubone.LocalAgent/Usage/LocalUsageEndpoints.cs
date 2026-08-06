using Hubone.Shared.Dto;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Hubone.LocalAgent.Usage;

/// <summary>
/// HUBONE 앱/다른 로컬 모듈이 유료 기능 호출 전에 두드리는 loopback 전용 HTTP API.
/// 절대 외부에 노출되지 않는다(Program.cs에서 127.0.0.1에만 바인딩) — 원격 명령 실행 통로가 아니다.
/// </summary>
public static class LocalUsageEndpoints
{
    public static void MapLocalUsageEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/local/usage");

        group.MapPost("/authorize", async (
            [FromBody] UsageAuthorizationRequest request,
            LocalUsageAuthorizationService service,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.ServiceCode))
            {
                return Results.BadRequest(new { message = "serviceCode is required." });
            }
            var response = await service.AuthorizeAsync(request, ct);
            return Results.Ok(response);
        });

        group.MapPost("/report/{authorizationId:guid}", async (
            Guid authorizationId,
            [FromBody] UsageCompletionRequest request,
            LocalUsageAuthorizationService service,
            CancellationToken ct) =>
        {
            try
            {
                var response = await service.ReportAsync(authorizationId, request, ct);
                return Results.Ok(response);
            }
            catch (LocalUsageAuthorizationNotFoundException)
            {
                return Results.NotFound(new { errorCode = HuboneErrorCodes.UsageAuthorizationNotFound });
            }
        });

        group.MapGet("/health", () => Results.Ok(new { status = "ok", timeUtc = DateTime.UtcNow }));
    }
}
