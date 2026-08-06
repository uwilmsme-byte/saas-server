namespace Hubone.Shared.Support;

public sealed record RedactionMatch(string Category, int Count);

/// <summary>
/// redaction 결과. RedactedText만 디스크/번들에 들어간다 — Matches는 "몇 건, 어떤 종류"만 담고
/// 원래 값은 어디에도 남기지 않는다(manifest에 그대로 직렬화해도 안전).
/// </summary>
public sealed class RedactionResult
{
    public required string RedactedText { get; set; }
    public List<RedactionMatch> Matches { get; set; } = new();
    public bool Truncated { get; set; }

    public int TotalRedactionCount => Matches.Sum(m => m.Count);
}

public static class RedactionCategories
{
    public const string PhoneNumber = "phone_number";
    public const string Email = "email";
    public const string ResidentRegistrationNumber = "resident_registration_number";
    public const string SecretKeyValue = "secret_key_value";
    public const string AuthorizationHeader = "authorization_header";
    public const string SipCredential = "sip_credential";
    public const string LongOpaqueToken = "long_opaque_token";
    public const string ExplicitPiiField = "explicit_pii_field";
    public const string TruncatedLine = "truncated_line";
    public const string TruncatedFile = "truncated_file";
}
