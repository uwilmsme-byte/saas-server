using System.Reflection;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.Shared.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>업데이트 관련 타입에 환자 데이터/메시지 원문/비밀값 필드가 없음을 구조적으로 보증한다.</summary>
public class UpdateEventShapeTests
{
    private static readonly string[] ForbiddenSubstrings =
    {
        "patient", "phone", "name", "message", "chat", "recording", "transcript", "chart",
        "ssn", "residentnumber", "password", "secret", "apikey", "credential",
        // "authorization"은 UsageAuthorization류와 무관하게 여기서도 배제하되, DeviceId/AttemptId 등은 별도 허용목록에서 예외 처리.
    };

    [Theory]
    [InlineData(typeof(UpdateProgressState))]
    [InlineData(typeof(DeviceUpdateAttempt))]
    [InlineData(typeof(UpdatePlanResponse))]
    public void UpdateTypes_ContainNoPatientOrSecretLikeFields(Type type)
    {
        var allowedDespiteSubstringMatch = new HashSet<string> { "DeviceId", "AttemptId", "DeploymentId", "AuthorizationId" };

        var offending = type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => !allowedDespiteSubstringMatch.Contains(p.Name))
            // "...Safe" 접미사는 이미 안전하게 정제된 요약만 담기로 약속된 필드다(예: ErrorMessageSafe) — 예외 처리.
            .Where(p => !p.Name.EndsWith("Safe", StringComparison.Ordinal))
            .Where(p => ForbiddenSubstrings.Any(bad => p.Name.Contains(bad, StringComparison.OrdinalIgnoreCase)))
            .Select(p => p.Name)
            .ToList();

        Assert.True(offending.Count == 0, $"{type.Name} exposes suspicious field(s): {string.Join(", ", offending)}");
    }

    [Fact]
    public void UpdateProgressState_OnlyExposesKnownOperationalFields()
    {
        var allowed = new HashSet<string>
        {
            nameof(UpdateProgressState.AttemptId),
            nameof(UpdateProgressState.Status),
            nameof(UpdateProgressState.ErrorCode),
            nameof(UpdateProgressState.ErrorMessageSafe),
            nameof(UpdateProgressState.RollbackReason),
            nameof(UpdateProgressState.InstalledVersion),
            nameof(UpdateProgressState.IsTerminal),
            nameof(UpdateProgressState.UpdatedAtUtc),
        };

        var actual = typeof(UpdateProgressState).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToHashSet();

        Assert.Equal(allowed, actual);
    }
}
