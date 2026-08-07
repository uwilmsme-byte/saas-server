using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Hubone.LocalAgent.Options;

namespace Hubone.LocalAgent.Diagnostics;

/// <summary>
/// HUBONE 앱(deskchat) 등 같은 호스트의 다른 프로세스가 "이 병원, 지금 정지 예정인가?"를 물어볼 수
/// 있는 loopback 전용 HTTP API. AgentWorker가 이미 주기적으로 써 두는 status.json을 그대로
/// 돌려준다 — 이용료 미납 등으로 구독이 grace 기간에 들어가면 DaysUntilSuspension이 채워지므로,
/// 이 값을 UI에 경고 배너로 띄우는 용도다(2026-08-07 추가). 절대 외부에 노출되지 않는다
/// (Program.cs에서 127.0.0.1에만 바인딩).
/// </summary>
public static class LocalStatusEndpoints
{
    public static void MapLocalStatusEndpoints(this WebApplication app)
    {
        app.MapGet("/local/status", (IOptions<LocalAgentOptions> options) =>
        {
            var path = options.Value.StatusFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return Results.Ok(new { available = false });
            }

            try
            {
                var json = File.ReadAllText(path);
                // 파일 자체는 AgentStatusFileWriter가 naming policy 없이(PascalCase) 써 두지만,
                // 이 API는 나머지 로컬 엔드포인트(/local/usage/health 등)와 마찬가지로 camelCase로
                // 내려줘야 클라이언트(deskchat)에서 일관되게 다룰 수 있다 — 그대로 패스스루하지
                // 않고 파싱 후 Results.Ok로 돌려 ASP.NET Core 기본 camelCase 직렬화를 태운다.
                var snapshot = JsonSerializer.Deserialize<AgentStatusSnapshot>(json);
                return Results.Ok(new { available = true, snapshot });
            }
            catch (IOException)
            {
                // AgentStatusFileWriter는 .tmp + File.Move로 원자적으로 갱신하지만, 아주 드물게
                // 그 사이에 읽으면 실패할 수 있다 — 500 대신 "아직 준비 안 됨"으로 취급한다.
                return Results.Ok(new { available = false });
            }
            catch (JsonException)
            {
                return Results.Ok(new { available = false });
            }
        });
    }
}
