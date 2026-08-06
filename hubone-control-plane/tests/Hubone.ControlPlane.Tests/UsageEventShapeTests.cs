using System.Reflection;
using Hubone.ControlPlane.Domain.Usage;
using Hubone.Shared.Dto;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>사용량 이벤트 관련 타입에 환자 데이터/개인정보 필드가 없음을 구조적으로 보증한다.</summary>
public class UsageEventShapeTests
{
    private static readonly string[] ForbiddenSubstrings =
    {
        "patient", "phone", "name", "message", "chat", "recording", "transcript", "chart",
        "ssn", "residentnumber", "password", "secret", "authorization", "jwt",
        // "token"은 ai.llm.*_tokens(사용량 단위)에 정당하게 등장하므로 제외한다.
    };

    [Theory]
    [InlineData(typeof(UsageEventDto))]
    [InlineData(typeof(UsageEvent))]
    public void UsageEventTypes_ContainNoPatientOrSecretLikeFields(Type type)
    {
        var offending = type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => ForbiddenSubstrings.Any(bad => p.Name.Contains(bad, StringComparison.OrdinalIgnoreCase)))
            .Select(p => p.Name)
            .ToList();

        Assert.True(offending.Count == 0, $"{type.Name} exposes suspicious field(s): {string.Join(", ", offending)}");
    }

    [Fact]
    public void UsageEventDto_OnlyExposesKnownOperationalFields()
    {
        var allowed = new HashSet<string>
        {
            nameof(UsageEventDto.EventId),
            nameof(UsageEventDto.ServiceCode),
            nameof(UsageEventDto.OccurredAtUtc),
            nameof(UsageEventDto.Quantity),
            nameof(UsageEventDto.Unit),
            nameof(UsageEventDto.Status),
            nameof(UsageEventDto.CorrelationId),
            nameof(UsageEventDto.MeteringVersion),
            nameof(UsageEventDto.MetadataJson),
        };

        var actual = typeof(UsageEventDto).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToHashSet();

        Assert.Equal(allowed, actual);
    }
}
