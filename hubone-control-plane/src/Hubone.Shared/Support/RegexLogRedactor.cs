using System.Text;
using System.Text.RegularExpressions;

namespace Hubone.Shared.Support;

/// <summary>
/// 정규식 기반 redaction 구현. UUID(장비/요청 id 등 운영에 필요한 값)는 먼저 보호해뒀다가
/// 마지막에 복원해서, "UUID가 아닌 긴 token"만 잡아내는 규칙과 충돌하지 않게 한다.
/// </summary>
public sealed partial class RegexLogRedactor : ILogRedactor
{
    // 제어 문자(U+0001)로 감싼 자리표시자 — 일반 로그 텍스트에 이 문자가 등장할 일이 없어
    // 복원 시 다른 숫자와 절대 혼동되지 않는다.
    private const string PlaceholderStart = "\u0001";
    private const string PlaceholderEnd = "\u0002";

    public RedactionResult Redact(string input, RedactionPolicy policy)
    {
        var counts = new Dictionary<string, int>();
        void Count(string category, int n)
        {
            if (n <= 0) return;
            counts[category] = counts.GetValueOrDefault(category) + n;
        }

        var lines = input.Replace("\r\n", "\n").Split('\n');
        var truncatedFile = lines.Length > policy.MaxLines;
        if (truncatedFile)
        {
            lines = lines[..policy.MaxLines];
        }

        var builder = new StringBuilder();
        var truncatedAnyLine = false;

        foreach (var rawLine in lines)
        {
            var line = rawLine;
            if (line.Length > policy.MaxLineLength)
            {
                line = line[..policy.MaxLineLength] + " …[TRUNCATED]";
                truncatedAnyLine = true;
            }

            line = RedactLine(line, policy, Count);
            builder.Append(line).Append('\n');
        }

        if (truncatedAnyLine)
        {
            Count(RedactionCategories.TruncatedLine, 1);
        }
        if (truncatedFile)
        {
            Count(RedactionCategories.TruncatedFile, 1);
        }

        return new RedactionResult
        {
            RedactedText = builder.ToString(),
            Matches = counts.Select(kv => new RedactionMatch(kv.Key, kv.Value)).ToList(),
            Truncated = truncatedFile || truncatedAnyLine,
        };
    }

    private static string RedactLine(string line, RedactionPolicy policy, Action<string, int> count)
    {
        // 1) UUID를 임시로 보호한다 — "장비/요청 id" 같은 운영상 필요한 값이 "긴 opaque token" 규칙에
        //    잘못 걸리지 않도록. 자리표시자는 제어문자로 감싸 일반 텍스트와 절대 안 겹친다.
        var protectedUuids = new List<string>();
        line = UuidPattern().Replace(line, m =>
        {
            protectedUuids.Add(m.Value);
            return $"{PlaceholderStart}{protectedUuids.Count - 1}{PlaceholderEnd}";
        });

        if (policy.MaskExplicitPiiFields)
        {
            var n = 0;
            line = ExplicitPiiFieldPattern().Replace(line, m => { n++; return $"{m.Groups["key"].Value}{m.Groups["sep"].Value}[REDACTED]"; });
            count(RedactionCategories.ExplicitPiiField, n);
        }

        if (policy.MaskTokensAndSecretsKeyValue)
        {
            var n = 0;
            line = SecretKeyValuePattern().Replace(line, m => { n++; return $"{m.Groups["key"].Value}{m.Groups["sep"].Value}[REDACTED]"; });
            count(RedactionCategories.SecretKeyValue, n);
        }

        if (policy.MaskAuthorizationHeader)
        {
            var n = 0;
            line = AuthorizationHeaderPattern().Replace(line, m => { n++; return $"{m.Groups["key"].Value}: [REDACTED]"; });
            count(RedactionCategories.AuthorizationHeader, n);
        }

        if (policy.MaskSipUriCredentials)
        {
            var n = 0;
            line = SipUriPattern().Replace(line, m => { n++; return "sip:[REDACTED]@" + m.Groups["host"].Value; });
            count(RedactionCategories.SipCredential, n);
        }

        if (policy.MaskResidentRegistrationNumbers)
        {
            var n = 0;
            line = ResidentRegistrationNumberPattern().Replace(line, _ => { n++; return "[REDACTED_RRN]"; });
            count(RedactionCategories.ResidentRegistrationNumber, n);
        }

        if (policy.MaskPhoneNumbers)
        {
            var n = 0;
            line = KoreanPhoneNumberPattern().Replace(line, m =>
            {
                n++;
                var digits = Regex.Replace(m.Value, "[^0-9]", "");
                var hasSeparator = m.Value.Contains('-');
                var last4 = digits[^4..];
                var prefix = digits[..3];
                return hasSeparator ? $"{prefix}-****-{last4}" : $"{prefix}****{last4}";
            });
            count(RedactionCategories.PhoneNumber, n);
        }

        if (policy.MaskEmails)
        {
            var n = 0;
            line = EmailPattern().Replace(line, _ => { n++; return "[REDACTED_EMAIL]"; });
            count(RedactionCategories.Email, n);
        }

        if (policy.MaskLongOpaqueTokens)
        {
            var n = 0;
            line = LongOpaqueTokenPattern().Replace(line, _ => { n++; return "[REDACTED_TOKEN]"; });
            count(RedactionCategories.LongOpaqueToken, n);
        }

        // 보호했던 UUID 복원 — 위에서 쓴 것과 정확히 같은 제어문자 자리표시자 형식만 매칭한다.
        line = ProtectedUuidPlaceholder().Replace(line, m => protectedUuids[int.Parse(m.Groups[1].Value)]);

        return line;
    }

    [GeneratedRegex("\u0001(\\d+)\u0002")]
    private static partial Regex ProtectedUuidPlaceholder();

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex UuidPattern();

    // patient_name=, phone_number=, chart_number= 같은 명시적 PII key-value.
    [GeneratedRegex(@"(?<key>(?i:patient[_\-]?name|phone[_\-]?number|chart[_\-]?number|date[_\-]?of[_\-]?birth|patient[_\-]?id))(?<sep>\s*[:=]\s*)(?<value>[^\s,;]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ExplicitPiiFieldPattern();

    // password=, token=, secret=, apikey=, api_key=, pwd= 등.
    [GeneratedRegex(@"(?<key>(?i:password|pwd|token|secret|api[_\-]?key|client[_\-]?secret|access[_\-]?key))(?<sep>\s*[:=]\s*)(?<value>[^\s,;]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SecretKeyValuePattern();

    [GeneratedRegex(@"(?<key>(?i:authorization))\s*:\s*\S+(\s+\S+)?", RegexOptions.IgnoreCase)]
    private static partial Regex AuthorizationHeaderPattern();

    [GeneratedRegex(@"sip:[^@\s]+@(?<host>[^\s;:]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SipUriPattern();

    [GeneratedRegex(@"\b\d{6}-[1-4]\d{6}\b")]
    private static partial Regex ResidentRegistrationNumberPattern();

    [GeneratedRegex(@"\b(01[0-9]-?\d{3,4}-?\d{4}|0(2|[3-6][1-5])-?\d{3,4}-?\d{4})\b")]
    private static partial Regex KoreanPhoneNumberPattern();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}\b")]
    private static partial Regex EmailPattern();

    // 20자 이상의 opaque 문자열(JWT, API key 등으로 흔한 형태) — UUID는 위에서 이미 보호됨.
    [GeneratedRegex(@"\b[A-Za-z0-9\-_\.]{20,}\b")]
    private static partial Regex LongOpaqueTokenPattern();
}
