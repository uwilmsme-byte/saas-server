using Hubone.Shared.Support;
using Xunit;

namespace Hubone.LocalAgent.Tests;

/// <summary>시나리오 #6: 전화번호/이메일/토큰/비밀번호/SIP/DB 비밀번호가 마스킹된다.</summary>
public class RegexLogRedactorTests
{
    private readonly RegexLogRedactor _redactor = new();
    private readonly RedactionPolicy _policy = RedactionPolicy.Default;

    [Fact]
    public void Redact_MasksKoreanPhoneNumber_KeepingPrefixAndLast4()
    {
        var result = _redactor.Redact("Call from 010-1234-5678 failed", _policy);

        Assert.Contains("010-****-5678", result.RedactedText);
        Assert.DoesNotContain("1234", result.RedactedText);
        Assert.Contains(result.Matches, m => m.Category == RedactionCategories.PhoneNumber);
    }

    [Fact]
    public void Redact_MasksAuthorizationHeader()
    {
        var result = _redactor.Redact("Authorization: Bearer abcdefghijklmnopqrstuvwxyz1234567890", _policy);

        Assert.Contains("Authorization: [REDACTED]", result.RedactedText);
        Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz1234567890", result.RedactedText);
    }

    [Theory]
    [InlineData("password=mysecret123456789", "password")]
    [InlineData("Password=SuperSecretPW", "Password")]
    [InlineData("db_password: hunter2hunter2", "db_password")]
    public void Redact_MasksPasswordKeyValue(string input, string keyName)
    {
        var result = _redactor.Redact(input, _policy);

        Assert.Contains($"{keyName}", result.RedactedText);
        Assert.Contains("[REDACTED]", result.RedactedText);
        Assert.Contains(result.Matches, m => m.Category == RedactionCategories.SecretKeyValue);
    }

    [Fact]
    public void Redact_MasksSipUriCredential_ButKeepsHost()
    {
        var result = _redactor.Redact("sip:1001:sipsecret@192.168.0.10;transport=udp registered", _policy);

        Assert.Contains("sip:[REDACTED]@192.168.0.10", result.RedactedText);
        Assert.DoesNotContain("sipsecret", result.RedactedText);
    }

    [Fact]
    public void Redact_MasksEmail()
    {
        var result = _redactor.Redact("contact test.user@example.com for help", _policy);

        Assert.DoesNotContain("test.user@example.com", result.RedactedText);
        Assert.Contains(result.Matches, m => m.Category == RedactionCategories.Email);
    }

    [Fact]
    public void Redact_MasksExplicitPiiField()
    {
        var result = _redactor.Redact("patient_name=Kim phone_number=010-9999-8888", _policy);

        Assert.Contains(result.Matches, m => m.Category == RedactionCategories.ExplicitPiiField);
        Assert.DoesNotContain("Kim", result.RedactedText);
    }

    [Fact]
    public void Redact_MasksResidentRegistrationNumber()
    {
        var result = _redactor.Redact("resident id 901231-1234567 stored", _policy);

        Assert.DoesNotContain("901231-1234567", result.RedactedText);
        Assert.Contains(result.Matches, m => m.Category == RedactionCategories.ResidentRegistrationNumber);
    }

    [Fact]
    public void Redact_PreservesOperationalUuid()
    {
        // 장비/요청 id 같은 운영상 필요한 UUID는 "긴 opaque token" 규칙에 걸려 마스킹되면 안 된다.
        const string uuid = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
        var result = _redactor.Redact($"device {uuid} connected", _policy);

        Assert.Contains(uuid, result.RedactedText);
    }

    [Fact]
    public void Redact_NeverRecordsOriginalMatchedValue()
    {
        // Matches는 (카테고리, 횟수)만 담는다 — 원본 비밀값이 결과 객체 어디에도 남지 않는지 확인한다.
        var result = _redactor.Redact("password=mysecret123456789", _policy);

        Assert.DoesNotContain(result.Matches, m => m.Category.Contains("mysecret"));
        var serialized = System.Text.Json.JsonSerializer.Serialize(result.Matches);
        Assert.DoesNotContain("mysecret123456789", serialized);
    }
}
