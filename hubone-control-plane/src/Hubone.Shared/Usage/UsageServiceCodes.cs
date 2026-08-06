using Hubone.Shared.Entitlements;

namespace Hubone.Shared.Usage;

/// <summary>
/// 초기 well-known 서비스 코드. 실제 Catalog는 DB(UsageServiceCatalog)가 authoritative하며
/// 이 상수들은 seed 기본값과 코드 상 오타 방지용일 뿐 — 새 서비스는 DB에만 추가해도 동작해야 한다.
/// </summary>
public static class UsageServiceCodes
{
    public const string AiSttSeconds = "ai.stt.seconds";
    public const string AiLlmInputTokens = "ai.llm.input_tokens";
    public const string AiLlmOutputTokens = "ai.llm.output_tokens";
    public const string MessagingSmsCount = "messaging.sms.count";
    public const string MessagingLmsCount = "messaging.lms.count";
    public const string MessagingMmsCount = "messaging.mms.count";
    public const string MessagingAlimtalkCount = "messaging.alimtalk.count";
    public const string MessagingWhatsappTemplateCount = "messaging.whatsapp.template.count";
    public const string StorageDiagnosticLogMb = "storage.diagnostic_log_mb";

    public static readonly IReadOnlyList<string> All = new[]
    {
        AiSttSeconds, AiLlmInputTokens, AiLlmOutputTokens,
        MessagingSmsCount, MessagingLmsCount, MessagingMmsCount,
        MessagingAlimtalkCount, MessagingWhatsappTemplateCount,
        StorageDiagnosticLogMb,
    };

    /// <summary>
    /// ServiceCode가 사용되려면 어떤 FeatureCode entitlement가 활성이어야 하는지의 기본 매핑.
    /// DB Catalog로 완전히 대체되기 전까지의 seed/기본값이며, 관리자가 TenantUsagePolicy로
    /// 개별 서비스를 끄고 켤 수 있는 것과는 별개로 "기능 카테고리 자체"가 꺼져 있으면 항상 거부된다.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> DefaultRequiredFeatureCode = new Dictionary<string, string>
    {
        [AiSttSeconds] = FeatureCodes.AiCloudFeatures,
        [AiLlmInputTokens] = FeatureCodes.AiCloudFeatures,
        [AiLlmOutputTokens] = FeatureCodes.AiCloudFeatures,
        [MessagingSmsCount] = FeatureCodes.MessagingAdvanced,
        [MessagingLmsCount] = FeatureCodes.MessagingAdvanced,
        [MessagingMmsCount] = FeatureCodes.MessagingAdvanced,
        [MessagingAlimtalkCount] = FeatureCodes.MessagingAdvanced,
        [MessagingWhatsappTemplateCount] = FeatureCodes.MessagingAdvanced,
        [StorageDiagnosticLogMb] = FeatureCodes.RemoteDiagnostics,
    };
}
