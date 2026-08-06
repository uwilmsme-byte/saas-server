using System.Reflection;
using Hubone.ControlPlane.Domain;
using Hubone.Shared.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// heartbeat 관련 타입에 환자 데이터/개인정보/비밀값을 암시하는 필드가 존재하지 않음을 구조적으로 보증한다.
/// 새 필드가 추가될 때 이 목록에 걸리면 리뷰에서 반드시 짚도록 하는 회귀 방지 테스트.
/// </summary>
public class HeartbeatPayloadShapeTests
{
    private static readonly string[] ForbiddenSubstrings =
    {
        "patient", "phone", "name", "message", "chat", "recording", "record" /* audio recording, not DB record row */,
        "transcript", "chart", "ssn", "residentnumber", "password", "secret", "token", "apikey", "authorization", "jwt",
    };

    [Theory]
    [InlineData(typeof(HeartbeatRequest))]
    [InlineData(typeof(DeviceHeartbeat))]
    public void HeartbeatTypes_ContainNoPatientOrSecretLikeFields(Type type)
    {
        var offending = type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => ForbiddenSubstrings.Any(bad => p.Name.Contains(bad, StringComparison.OrdinalIgnoreCase)))
            // Id/DeviceId/RecordedAtUtc 등은 정당한 식별자/타임스탬프이므로 명시적으로 허용
            .Where(p => p.Name is not ("Id" or "DeviceId" or "RecordedAtUtc"))
            .Select(p => p.Name)
            .ToList();

        Assert.True(offending.Count == 0, $"{type.Name} exposes suspicious field(s): {string.Join(", ", offending)}");
    }

    [Fact]
    public void HeartbeatRequest_OnlyExposesKnownOperationalFields()
    {
        var allowed = new HashSet<string>
        {
            nameof(HeartbeatRequest.HuboneServiceStatus),
            nameof(HeartbeatRequest.PbxServiceStatus),
            nameof(HeartbeatRequest.DatabaseServiceStatus),
            nameof(HeartbeatRequest.DiskFreeBytes),
            nameof(HeartbeatRequest.MemoryAvailableBytes),
            nameof(HeartbeatRequest.UptimeSeconds),
            nameof(HeartbeatRequest.AgentVersion),
            nameof(HeartbeatRequest.AppVersion),
            nameof(HeartbeatRequest.HealthStatus),
            nameof(HeartbeatRequest.ErrorCodes),
            nameof(HeartbeatRequest.UsageQueueLength),
            nameof(HeartbeatRequest.UsageQueueOldestPendingAtUtc),
            nameof(HeartbeatRequest.UsageLastSyncSuccessAtUtc),
        };

        var actual = typeof(HeartbeatRequest).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToHashSet();

        Assert.Equal(allowed, actual);
    }
}
