namespace Hubone.Updater.Options;

/// <summary>appsettings.json / EnvironmentFile의 "Updater" 섹션.</summary>
public sealed class UpdaterOptions
{
    public const string SectionName = "Updater";

    public string Product { get; set; } = "HuboneServer";

    /// <summary>presigned artifact URL이 상대경로일 때 붙일 Control Plane base URL. device credential은 필요 없다.</summary>
    public string ControlPlaneBaseUrl { get; set; } = "https://localhost:8443/";

    /// <summary>release manifest 서명 검증용 Ed25519 public key. entitlement/usage와 별개 키.</summary>
    public required string UpdateSigningPublicKeyBase64 { get; set; }

    // --- 디렉터리 구조 (README "핵심 안전 원칙 3" 참고) ---
    public string OptRoot { get; set; } = "/opt/hubone";
    public string ReleasesDirName { get; set; } = "releases";
    public string StagingDirName { get; set; } = "staging";
    public string SharedDirName { get; set; } = "shared";
    public string CurrentLinkName { get; set; } = "current";
    public string PreviousLinkName { get; set; } = "previous";

    public string SharedDirectory => Path.Combine(OptRoot, SharedDirName);
    public string StagingDirectory => Path.Combine(OptRoot, StagingDirName);
    public string ReleasesDirectory => Path.Combine(OptRoot, ReleasesDirName);
    public string CurrentLinkPath => Path.Combine(OptRoot, CurrentLinkName);
    public string PreviousLinkPath => Path.Combine(OptRoot, PreviousLinkName);

    public string UpdateStateFilePath => Path.Combine(SharedDirectory, "update-state.json");
    public string PlanHandoffFilePath => Path.Combine(SharedDirectory, "update-plan.json");
    public string ProgressHandoffFilePath => Path.Combine(SharedDirectory, "update-progress.json");
    public string BackupsDirectory => Path.Combine(SharedDirectory, "backups");
    public string UpdaterLogDirectory => Path.Combine(SharedDirectory, "logs", "updater");

    // --- systemd / 로컬 HUBONE 앱 ---
    public string HuboneServiceUnitName { get; set; } = "hubone.service";
    public int GracefulStopTimeoutSeconds { get; set; } = 60;

    /// <summary>local HUBONE 앱의 헬스체크 base URL (Updater가 로컬에서 호출).</summary>
    public string HealthCheckBaseUrl { get; set; } = "http://127.0.0.1:5000";
    public int DefaultHealthCheckTimeoutSeconds { get; set; } = 180;
    public int StabilityObservationMinutes { get; set; } = 5;

    // --- 사전 점검 ---
    public long MinimumFreeDiskBytes { get; set; } = 2L * 1024 * 1024 * 1024; // 2 GiB
    public string DatabaseBackupScriptPath { get; set; } = "/opt/hubone/shared/hooks/backup.sh";
    public int BackupRetentionCount { get; set; } = 10;
    public int BackupRetentionDays { get; set; } = 30;

    // --- polling / lock ---
    public int PollIntervalSeconds { get; set; } = 300;
    public string LockFilePath => Path.Combine(SharedDirectory, "updater.lock");

    public string AgentVersion { get; set; } = "0.1.0";
}
