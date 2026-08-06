using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Hubone.Updater.Abstractions;

/// <summary>
/// `asterisk -rx "core show channels count"`(읽기 전용 CLI 조회)로 현재 통화 수를 확인한다.
/// 이 클래스는 Asterisk 설정을 바꾸거나 통화를 종료하는 기능을 전혀 갖지 않는다.
/// </summary>
public sealed partial class AsteriskCallActivityChecker : ICallActivityChecker
{
    private readonly ILogger<AsteriskCallActivityChecker> _logger;

    public AsteriskCallActivityChecker(ILogger<AsteriskCallActivityChecker> logger) => _logger = logger;

    public async Task<int> GetActiveCallCountAsync(CancellationToken ct = default)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "asterisk",
                    ArgumentList = { "-rx", "core show channels count" },
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                },
            };
            process.Start();
            var stdout = await process.StandardOutput.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            // 출력 예: "5 active channels\n2 active calls\n0 calls processed"
            var match = ActiveCallsRegex().Match(stdout);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var count))
            {
                return count;
            }

            _logger.LogWarning("Could not parse Asterisk active call count from output: {Output}", stdout);
            return int.MaxValue; // 파싱 실패 시 "통화 중"으로 보수적으로 취급 — 업데이트를 함부로 진행하지 않는다.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query Asterisk channel count; treating as active calls present (fail safe).");
            return int.MaxValue;
        }
    }

    [GeneratedRegex(@"(\d+)\s+active call")]
    private static partial Regex ActiveCallsRegex();
}
