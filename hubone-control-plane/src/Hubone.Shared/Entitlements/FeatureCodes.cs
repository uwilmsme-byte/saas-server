namespace Hubone.Shared.Entitlements;

/// <summary>알려진 FeatureCode 상수. 새 기능 추가 시 여기 확장. Api/LocalAgent/Domain 공용.</summary>
public static class FeatureCodes
{
    /// <summary>항상 활성 취급 — 중앙 장애/구독 만료와 무관하게 켜져 있어야 하는 로컬 핵심 기능.</summary>
    public const string CoreLocalOperations = "core.local_operations";
    public const string RemoteStatusMonitoring = "remote.status_monitoring";
    public const string RemoteUpdates = "remote.updates";
    public const string RemoteDiagnostics = "remote.diagnostics";
    public const string AiCloudFeatures = "ai.cloud_features";
    public const string MessagingAdvanced = "messaging.advanced";
    public const string Multilingual = "multilingual";

    public static readonly IReadOnlyList<string> All = new[]
    {
        CoreLocalOperations,
        RemoteStatusMonitoring,
        RemoteUpdates,
        RemoteDiagnostics,
        AiCloudFeatures,
        MessagingAdvanced,
        Multilingual,
    };
}
