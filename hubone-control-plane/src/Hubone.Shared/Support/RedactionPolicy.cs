namespace Hubone.Shared.Support;

/// <summary>
/// 로그 redaction 정책. profile마다 버전을 못박아 DiagnosticBundle에 어떤 규칙으로 마스킹했는지
/// 남길 수 있게 한다(RedactionPolicyVersion). 규칙을 바꾸면 버전을 올린다.
/// </summary>
public sealed class RedactionPolicy
{
    public string Version { get; set; } = "1.0";

    public bool MaskPhoneNumbers { get; set; } = true;
    public bool MaskEmails { get; set; } = true;
    public bool MaskResidentRegistrationNumbers { get; set; } = true;
    public bool MaskTokensAndSecretsKeyValue { get; set; } = true;
    public bool MaskAuthorizationHeader { get; set; } = true;
    public bool MaskSipUriCredentials { get; set; } = true;
    public bool MaskLongOpaqueTokens { get; set; } = true;
    public bool MaskExplicitPiiFields { get; set; } = true;

    /// <summary>이 길이를 넘는 줄은 잘라내고 truncated로 표시한다(비정상적으로 긴 줄 방어).</summary>
    public int MaxLineLength { get; set; } = 5000;

    /// <summary>파일당 처리할 최대 줄 수. 넘으면 나머지는 버리고 truncated로 표시한다.</summary>
    public int MaxLines { get; set; } = 20000;

    public static RedactionPolicy Default => new();
}
