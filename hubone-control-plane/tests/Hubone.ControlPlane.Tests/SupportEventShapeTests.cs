using System.Reflection;
using Hubone.ControlPlane.Domain.Support;
using Hubone.Shared.Dto;
using Hubone.Shared.Support;
using Xunit;

namespace Hubone.ControlPlane.Tests;

/// <summary>
/// 4단계 진단/원격조치 관련 타입에 환자 데이터/메시지 원문/통화 녹음/비밀값 필드가 없음을 구조적으로
/// 보증한다(요구사항 #8: "번들에 환자명/전화번호/메시지/통화녹음이 담기지 않는다"의 타입 레벨 증적).
/// </summary>
public class SupportEventShapeTests
{
    private static readonly string[] ForbiddenSubstrings =
    {
        "patient", "phone", "name", "message", "chat", "recording", "transcript", "chart",
        "ssn", "residentnumber", "password", "secret", "apikey", "credential", "birthdate", "dob",
    };

    [Theory]
    [InlineData(typeof(DiagnosticRequest))]
    [InlineData(typeof(DiagnosticBundle))]
    [InlineData(typeof(BundleManifest))]
    [InlineData(typeof(BundleManifestItem))]
    [InlineData(typeof(RemoteActionRequest))]
    [InlineData(typeof(DiagnosticCompleteRequest))]
    [InlineData(typeof(RemoteActionCompleteRequest))]
    public void SupportTypes_ContainNoPatientOrSecretLikeFields(Type type)
    {
        // DeviceId/RequestId류의 식별자 필드는 부분 문자열이 겹칠 뿐 실제로는 안전한 운영 식별자다.
        var allowedDespiteSubstringMatch = new HashSet<string>
        {
            "DeviceId", "TenantId", "SiteId", "IncidentId", "RequestId", "ActionId", "DiagnosticRequestId",
            "RequestedByAdminId", "ClinicDecisionBy", "DecidedBy",
        };

        var offending = type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => !allowedDespiteSubstringMatch.Contains(p.Name))
            .Where(p => !p.Name.EndsWith("Safe", StringComparison.Ordinal))
            // MessageToClinic은 예외: "운영자가 병원에 보내는 안내문"으로 정의돼 있고 환자정보를 담지 않기로
            // 운영 규칙에 명시돼 있다(강제 검증은 못하지만, 필드 자체는 대화/메시지 "원문"이 아니다).
            .Where(p => p.Name != "MessageToClinic")
            .Where(p => ForbiddenSubstrings.Any(bad => p.Name.Contains(bad, StringComparison.OrdinalIgnoreCase)))
            .Select(p => p.Name)
            .ToList();

        Assert.True(offending.Count == 0, $"{type.Name} exposes suspicious field(s): {string.Join(", ", offending)}");
    }

    [Fact]
    public void RedactionResult_NeverExposesOriginalMatchedText()
    {
        // RedactionMatch는 (카테고리, 횟수)만 담는다 — 원본 문자열을 담을 수 있는 필드 자체가 없다.
        var properties = typeof(RedactionMatch).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToHashSet();
        Assert.Equal(new HashSet<string> { "Category", "Count" }, properties);
    }
}
