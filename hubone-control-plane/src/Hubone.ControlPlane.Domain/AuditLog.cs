namespace Hubone.ControlPlane.Domain;

/// <summary>권한/장비 등록/관리자 변경 등 보안에 중요한 이벤트 기록. 삭제/수정하지 않는다(append-only).</summary>
public class AuditLog
{
    public long Id { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? DeviceId { get; set; }
    public ActorType ActorType { get; set; }
    public required string ActorId { get; set; }
    public required string Action { get; set; }
    public required string TargetType { get; set; }
    public required string TargetId { get; set; }
    public string? MetadataJson { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Action 문자열 상수 — 자유 문자열 오타 방지용.</summary>
public static class AuditActions
{
    public const string TenantCreated = "tenant.created";
    public const string SiteCreated = "site.created";
    public const string EnrollmentTokenIssued = "enrollment_token.issued";
    public const string DeviceEnrolled = "device.enrolled";
    public const string DeviceRevoked = "device.revoked";
    public const string EntitlementChanged = "entitlement.changed";

    public const string UsagePolicyChanged = "usage.policy.changed";
    public const string UsageHardLimitChanged = "usage.hard_limit.changed";
    public const string UsageManualAdjustment = "usage.manual_adjustment";
    public const string RateCardCreated = "usage.rate_card.created";
    public const string RateCardActivated = "usage.rate_card.activated";
    public const string RateCardRetired = "usage.rate_card.retired";
    public const string UsageCatalogEntryCreated = "usage.catalog_entry.created";
    public const string UsageCatalogEntryUpdated = "usage.catalog_entry.updated";
    public const string PlanCreated = "plan.created";
    public const string PlanUpdated = "plan.updated";
    public const string PlanActivated = "plan.activated";
    public const string PlanRetired = "plan.retired";
    public const string TenantSubscriptionChanged = "tenant.subscription.changed";
    public const string UsagePlanAllowanceChanged = "usage.plan_allowance.changed";
    public const string UsagePlanAllowanceDeleted = "usage.plan_allowance.deleted";
    public const string UsageEventPermanentlyRejected = "usage.event.permanently_rejected";
    public const string DeviceSyncFailureRepeated = "device.sync_failure.repeated";
    public const string UsageOfflineEmergencyAllowanceExceeded = "usage.offline_emergency_allowance.exceeded";
    public const string TenantPortalApiKeyIssued = "tenant_portal_api_key.issued";
    public const string TenantPortalApiKeyRevoked = "tenant_portal_api_key.revoked";

    public const string ReleaseCreated = "release.created";
    public const string ReleasePublished = "release.published";
    public const string ReleaseWithdrawn = "release.withdrawn";
    public const string DeploymentCreated = "deployment.created";
    public const string DeploymentPaused = "deployment.paused";
    public const string DeploymentResumed = "deployment.resumed";
    public const string DeploymentCancelled = "deployment.cancelled";
    public const string DeviceUpdatePolicyChanged = "device_update_policy.changed";
    public const string DeviceUpdateCommandIssued = "device_update_command.issued";
    public const string UpdateAttemptRolledBack = "update_attempt.rolled_back";
    public const string UpdateAttemptFailed = "update_attempt.failed";

    public const string DiagnosticRequestCreated = "diagnostic_request.created";
    public const string DiagnosticRequestCancelled = "diagnostic_request.cancelled";
    public const string DiagnosticRequestApproved = "diagnostic_request.approved";
    public const string DiagnosticRequestRejected = "diagnostic_request.rejected";
    public const string DiagnosticBundleUploaded = "diagnostic_bundle.uploaded";
    public const string DiagnosticBundleDownloadUrlIssued = "diagnostic_bundle.download_url_issued";
    public const string DiagnosticBundleDeleted = "diagnostic_bundle.deleted";
    public const string RemoteActionRequested = "remote_action.requested";
    public const string RemoteActionApproved = "remote_action.approved";
    public const string RemoteActionRejected = "remote_action.rejected";
    public const string RemoteActionCancelled = "remote_action.cancelled";
    public const string RemoteActionCompleted = "remote_action.completed";

    public const string TenantSignupRequestSubmitted = "tenant_signup_request.submitted";
    public const string TenantSignupRequestApproved = "tenant_signup_request.approved";
    public const string TenantSignupRequestRejected = "tenant_signup_request.rejected";

    public const string ProductCreated = "billing.product.created";
    public const string ProductUpdated = "billing.product.updated";
    public const string ContractCreated = "billing.contract.created";
    public const string ContractUpdated = "billing.contract.updated";
    public const string ContractActivated = "billing.contract.activated";
    public const string ContractEnded = "billing.contract.ended";
    public const string ContractCancelled = "billing.contract.cancelled";
    public const string ContractSubscriptionFeaturesRestricted = "billing.contract.subscription_features_restricted";
    public const string ContractSubscriptionFeaturesRestored = "billing.contract.subscription_features_restored";
    public const string BillingPeriodGenerated = "billing.period.generated";
    public const string InvoiceDraftCreated = "billing.invoice.draft_created";
    public const string InvoiceRecalculated = "billing.invoice.recalculated";
    public const string InvoiceSubmittedForReview = "billing.invoice.submitted_for_review";
    public const string InvoiceIssued = "billing.invoice.issued";
    public const string InvoiceVoided = "billing.invoice.voided";
    public const string PaymentRecorded = "billing.payment.recorded";
    public const string AdjustmentCreated = "billing.adjustment.created";
}
