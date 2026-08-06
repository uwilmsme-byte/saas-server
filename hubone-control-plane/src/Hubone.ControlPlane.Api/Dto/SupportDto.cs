namespace Hubone.ControlPlane.Api.Dto;

public sealed class CreateDiagnosticRequestRequest
{
    public Guid SiteId { get; set; }
    public Guid DeviceId { get; set; }
    public required string ProfileCode { get; set; }
    public string? ReasonCode { get; set; }
    public string? MessageToClinic { get; set; }
    public Guid? IncidentId { get; set; }
}

public sealed class DiagnosticRequestResponse
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SiteId { get; set; }
    public Guid DeviceId { get; set; }
    public Guid? IncidentId { get; set; }
    public required string RequestedByAdminId { get; set; }
    public required string ProfileCode { get; set; }
    public string? ReasonCode { get; set; }
    public string? MessageToClinic { get; set; }
    public required string Status { get; set; }
    public DateTime RequestedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ClinicDecisionAtUtc { get; set; }
    public string? ClinicDecisionBy { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? FailureCode { get; set; }
}

public sealed class DiagnosticBundleResponse
{
    public Guid Id { get; set; }
    public Guid DiagnosticRequestId { get; set; }
    public required string ProfileCode { get; set; }
    public required string Sha256 { get; set; }
    public long SizeBytes { get; set; }
    public required string EncryptionMode { get; set; }
    public required string RedactionPolicyVersion { get; set; }
    public string? RedactionSummaryJson { get; set; }
    public string? BundleManifestJson { get; set; }
    public DateTime UploadedAtUtc { get; set; }
    public DateTime RetentionUntilUtc { get; set; }
    public required string Status { get; set; }
}

public sealed class DiagnosticBundleDownloadUrlResponse
{
    public required string DownloadUrl { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}

public sealed class CreateRemoteActionRequestRequest
{
    public Guid DeviceId { get; set; }

    /// <summary>RemoteActionCode 문자열 — 5개 허용 목록 밖의 값은 400으로 거부된다.</summary>
    public required string ActionCode { get; set; }

    public string? ParametersJson { get; set; }
    public Guid? IncidentId { get; set; }
}

public sealed class RemoteActionRequestResponse
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid DeviceId { get; set; }
    public Guid? IncidentId { get; set; }
    public required string ActionCode { get; set; }
    public required string RequestedByAdminId { get; set; }
    public required string Status { get; set; }
    public string? ParametersJson { get; set; }
    public string? ResultJson { get; set; }
    public DateTime RequestedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ClinicDecisionAtUtc { get; set; }
    public string? ClinicDecisionBy { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? FailureCode { get; set; }
}
