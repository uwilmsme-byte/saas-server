using Hubone.ControlPlane.Domain;
using Hubone.ControlPlane.Domain.Billing;
using Hubone.ControlPlane.Domain.Support;
using Hubone.ControlPlane.Domain.Updates;
using Hubone.ControlPlane.Domain.Usage;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Persistence;

public class ControlPlaneDbContext : DbContext
{
    public ControlPlaneDbContext(DbContextOptions<ControlPlaneDbContext> options) : base(options)
    {
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<TenantSignupRequest> TenantSignupRequests => Set<TenantSignupRequest>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<EnrollmentToken> EnrollmentTokens => Set<EnrollmentToken>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<FeatureEntitlement> FeatureEntitlements => Set<FeatureEntitlement>();
    public DbSet<DeviceHeartbeat> DeviceHeartbeats => Set<DeviceHeartbeat>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<UsageServiceCatalog> UsageServiceCatalogs => Set<UsageServiceCatalog>();
    public DbSet<UsagePlanAllowance> UsagePlanAllowances => Set<UsagePlanAllowance>();
    public DbSet<TenantUsagePolicy> TenantUsagePolicies => Set<TenantUsagePolicy>();
    public DbSet<UsageEvent> UsageEvents => Set<UsageEvent>();
    public DbSet<UsageMonthlySummary> UsageMonthlySummaries => Set<UsageMonthlySummary>();
    public DbSet<UsageAuthorization> UsageAuthorizations => Set<UsageAuthorization>();
    public DbSet<UsageAlert> UsageAlerts => Set<UsageAlert>();
    public DbSet<RateCard> RateCards => Set<RateCard>();
    public DbSet<RateCardItem> RateCardItems => Set<RateCardItem>();
    public DbSet<TenantPortalApiKey> TenantPortalApiKeys => Set<TenantPortalApiKey>();

    public DbSet<SoftwareRelease> SoftwareReleases => Set<SoftwareRelease>();
    public DbSet<UpdateRing> UpdateRings => Set<UpdateRing>();
    public DbSet<DeviceUpdatePolicy> DeviceUpdatePolicies => Set<DeviceUpdatePolicy>();
    public DbSet<Deployment> Deployments => Set<Deployment>();
    public DbSet<DeviceUpdateAttempt> DeviceUpdateAttempts => Set<DeviceUpdateAttempt>();
    public DbSet<DeviceUpdateCommand> DeviceUpdateCommands => Set<DeviceUpdateCommand>();
    public DbSet<UpdateAlert> UpdateAlerts => Set<UpdateAlert>();

    public DbSet<DiagnosticProfile> DiagnosticProfiles => Set<DiagnosticProfile>();
    public DbSet<DiagnosticRequest> DiagnosticRequests => Set<DiagnosticRequest>();
    public DbSet<DiagnosticBundle> DiagnosticBundles => Set<DiagnosticBundle>();
    public DbSet<DiagnosticBundleAccessLog> DiagnosticBundleAccessLogs => Set<DiagnosticBundleAccessLog>();
    public DbSet<RemoteActionRequest> RemoteActionRequests => Set<RemoteActionRequest>();
    public DbSet<SupportAlert> SupportAlerts => Set<SupportAlert>();

    public DbSet<ProductCatalogItem> ProductCatalogItems => Set<ProductCatalogItem>();
    public DbSet<CustomerContract> CustomerContracts => Set<CustomerContract>();
    public DbSet<ContractLineItem> ContractLineItems => Set<ContractLineItem>();
    public DbSet<BillingPeriod> BillingPeriods => Set<BillingPeriod>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLineItem> InvoiceLineItems => Set<InvoiceLineItem>();
    public DbSet<PaymentRecord> PaymentRecords => Set<PaymentRecord>();
    public DbSet<BillingAdjustment> BillingAdjustments => Set<BillingAdjustment>();
    public DbSet<BillingAlert> BillingAlerts => Set<BillingAlert>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.Name);
        });

        modelBuilder.Entity<Site>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasOne(x => x.Tenant).WithMany(t => t.Sites)
                .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EnrollmentToken>(e =>
        {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne(x => x.Site).WithMany(s => s.EnrollmentTokens)
                .HasForeignKey(x => x.SiteId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Device>(e =>
        {
            e.Property(x => x.DeviceType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.EnrollmentStatus).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.CredentialHash).IsUnique();
            e.HasOne(x => x.Tenant).WithMany(t => t.Devices)
                .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Site).WithMany(s => s.Devices)
                .HasForeignKey(x => x.SiteId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Subscription>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasOne(x => x.Tenant).WithMany(t => t.Subscriptions)
                .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FeatureEntitlement>(e =>
        {
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.TenantId, x.FeatureCode }).IsUnique();
            e.HasOne(x => x.Tenant).WithMany(t => t.FeatureEntitlements)
                .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeviceHeartbeat>(e =>
        {
            e.Property(x => x.HealthStatus).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.DeviceId, x.RecordedAtUtc });
            e.HasOne(x => x.Device).WithMany(d => d.Heartbeats)
                .HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.Property(x => x.ActorType).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.CreatedAtUtc);
            // 감사 로그는 append-only 성격이라 Tenant/Device 삭제에 종속시키지 않는다(참조 무결성 강제 안 함).
            e.HasIndex(x => x.TenantId);
            e.HasIndex(x => x.DeviceId);
        });

        modelBuilder.Entity<UsageServiceCatalog>(e =>
        {
            e.HasIndex(x => x.ServiceCode).IsUnique();
        });

        modelBuilder.Entity<Plan>(e =>
        {
            e.Property(x => x.MonthlyPriceKrw).HasPrecision(18, 2);
            e.Property(x => x.BillingType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.PlanCode).IsUnique();
        });

        modelBuilder.Entity<UsagePlanAllowance>(e =>
        {
            e.Property(x => x.IncludedQuantity).HasPrecision(18, 4);
            e.Property(x => x.HardLimitQuantity).HasPrecision(18, 4);
            e.Property(x => x.OfflineEmergencyAllowance).HasPrecision(18, 4);
            e.HasIndex(x => new { x.PlanCode, x.ServiceCode }).IsUnique();
        });

        modelBuilder.Entity<TenantUsagePolicy>(e =>
        {
            e.Property(x => x.IncludedQuantityOverride).HasPrecision(18, 4);
            e.Property(x => x.HardLimitQuantityOverride).HasPrecision(18, 4);
            e.Property(x => x.OfflineEmergencyAllowanceOverride).HasPrecision(18, 4);
            e.HasIndex(x => new { x.TenantId, x.ServiceCode }).IsUnique();
        });

        modelBuilder.Entity<UsageEvent>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.EventId).IsUnique(); // 중복 전송 방지의 핵심
            e.HasIndex(x => new { x.TenantId, x.ServiceCode, x.OccurredAtUtc });
            e.HasIndex(x => x.DeviceId);
            // 원장은 append-only이며 Tenant/Device 삭제 정책과 독립적으로 남아야 하므로 FK 강제하지 않는다.
        });

        modelBuilder.Entity<UsageMonthlySummary>(e =>
        {
            e.Property(x => x.IncludedQuantity).HasPrecision(18, 4);
            e.Property(x => x.ConsumedQuantity).HasPrecision(18, 4);
            e.Property(x => x.PendingQuantity).HasPrecision(18, 4);
            e.Property(x => x.RemainingQuantity).HasPrecision(18, 4);
            e.Property(x => x.HardLimitQuantity).HasPrecision(18, 4);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.TenantId, x.ServiceCode, x.PeriodStartUtc }).IsUnique();
        });

        modelBuilder.Entity<UsageAuthorization>(e =>
        {
            e.Property(x => x.RequestedQuantity).HasPrecision(18, 4);
            e.Property(x => x.ApprovedQuantity).HasPrecision(18, 4);
            e.Property(x => x.Decision).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.AuthorizationId).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.DeviceId, x.CreatedAtUtc });
        });

        modelBuilder.Entity<UsageAlert>(e =>
        {
            e.Property(x => x.AlertType).HasConversion<string>().HasMaxLength(64);
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(32);
            // 동일 (Tenant, Service, AlertType, Period, DedupeKey) 조합의 임계치 알림은 한 번만 발송한다.
            e.HasIndex(x => new { x.TenantId, x.ServiceCode, x.AlertType, x.PeriodStartUtc, x.DedupeKey });
        });

        modelBuilder.Entity<RateCard>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.Version).IsUnique();
            e.HasMany(x => x.Items).WithOne(x => x.RateCard!)
                .HasForeignKey(x => x.RateCardId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RateCardItem>(e =>
        {
            // 이 리포지토리는 자동 생성 migration에서 RenameColumn/DropColumn을 금지한다(MigrationSafetyTests).
            // UnitPrice → UnitPriceExcludingVat 개명은 rename 대신 expand 방식으로 처리한다:
            // 예전 컬럼은 CLR 프로퍼티 없는 shadow property로 남겨(값 보존, 코드에서는 더 이상 사용하지 않음)
            // 새 컬럼을 별도로 추가한다. 실제 컬럼 제거는 별도의 수동 승인된 contract 마이그레이션에서 처리한다.
            e.Property<decimal>("UnitPrice").HasPrecision(18, 4);
            e.Property(x => x.UnitPriceExcludingVat).HasPrecision(18, 4);
            e.Property(x => x.MinimumBillableQuantity).HasPrecision(18, 4);
            e.Property(x => x.VatRate).HasPrecision(5, 4);
            e.Property(x => x.BillingUnit).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.IncludedQuantity).HasPrecision(18, 4);
            e.Property(x => x.OverageUnitPriceExcludingVat).HasPrecision(18, 4);
            // 항목당 ServiceCode(종량) 또는 ProductCode(구독/일회성) 중 정확히 하나만 채워지므로,
            // 각각 채워진 경우에만 유효한 필터드 unique index로 자연키 중복을 막는다.
            e.HasIndex(x => new { x.RateCardId, x.ServiceCode }).IsUnique()
                .HasFilter("\"ServiceCode\" IS NOT NULL");
            e.HasIndex(x => new { x.RateCardId, x.ProductCode }).IsUnique()
                .HasFilter("\"ProductCode\" IS NOT NULL");
        });

        modelBuilder.Entity<TenantPortalApiKey>(e =>
        {
            e.HasIndex(x => x.KeyHash).IsUnique();
            e.HasIndex(x => x.TenantId);
        });

        modelBuilder.Entity<SoftwareRelease>(e =>
        {
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.Product, x.Version }).IsUnique(); // 버전 중복 금지
            e.HasIndex(x => new { x.Product, x.Channel, x.Status });
        });

        modelBuilder.Entity<UpdateRing>(e =>
        {
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<DeviceUpdatePolicy>(e =>
        {
            e.HasIndex(x => x.DeviceId).IsUnique(); // 장비당 정책 1개
            e.HasOne(x => x.UpdateRing).WithMany()
                .HasForeignKey(x => x.UpdateRingId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Deployment>(e =>
        {
            e.Property(x => x.TargetType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.TargetType, x.TargetId, x.Status });
            e.HasOne(x => x.Release).WithMany()
                .HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DeviceUpdateAttempt>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.DeviceId, x.Status });
            e.HasIndex(x => new { x.DeploymentId, x.DeviceId });
            // Pending/active 상태 attempt는 (Device, TargetVersion) 조합으로 유일해야
            // "같은 버전 중복 attempt 금지" 요구사항을 DB 레벨에서도 보증할 수 있다.
            // (부분 유니크 인덱스는 공급자별로 달라 여기서는 애플리케이션 계층에서 강제하고,
            //  조회 성능을 위한 일반 인덱스만 둔다.)
        });

        modelBuilder.Entity<DeviceUpdateCommand>(e =>
        {
            e.Property(x => x.CommandType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.DeviceId, x.Status });
        });

        modelBuilder.Entity<UpdateAlert>(e =>
        {
            e.Property(x => x.AlertType).HasConversion<string>().HasMaxLength(64);
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.TenantId, x.DeviceId, x.AlertType, x.DedupeKey });
        });

        modelBuilder.Entity<DiagnosticProfile>(e =>
        {
            e.HasIndex(x => x.ProfileCode).IsUnique();
        });

        modelBuilder.Entity<DiagnosticRequest>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.TenantId, x.DeviceId, x.Status });
            e.HasIndex(x => x.ExpiresAtUtc);
            // 병원 승인/원장 성격이 섞여 있어 Tenant/Device 삭제 정책과 독립적으로 남아야 하므로 FK 강제하지 않는다.
        });

        modelBuilder.Entity<DiagnosticBundle>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.DiagnosticRequestId).IsUnique(); // 요청당 번들 1개
            e.HasIndex(x => new { x.TenantId, x.Status });
            e.HasIndex(x => x.RetentionUntilUtc); // 만료 정리 스케줄러 조회용
            e.HasIndex(x => x.StorageObjectKey).IsUnique();
        });

        modelBuilder.Entity<DiagnosticBundleAccessLog>(e =>
        {
            e.Property(x => x.ActorType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Action).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.DiagnosticBundleId, x.CreatedAtUtc });
        });

        modelBuilder.Entity<RemoteActionRequest>(e =>
        {
            e.Property(x => x.ActionCode).HasConversion<string>().HasMaxLength(64);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.TenantId, x.DeviceId, x.Status });
            e.HasIndex(x => x.ExpiresAtUtc);
        });

        modelBuilder.Entity<SupportAlert>(e =>
        {
            e.Property(x => x.AlertType).HasConversion<string>().HasMaxLength(64);
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.TenantId, x.DeviceId, x.AlertType, x.DedupeKey });
        });

        modelBuilder.Entity<TenantSignupRequest>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.SubmittedAtUtc);
            // 승인 전에는 어떤 Tenant/Site와도 연결이 없으므로 FK를 강제하지 않는다.
        });

        // ===== 5단계: 구독·과금·청구 =====

        modelBuilder.Entity<ProductCatalogItem>(e =>
        {
            e.Property(x => x.ProductType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.BillingUnit).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.ProductCode).IsUnique();
        });

        modelBuilder.Entity<CustomerContract>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.BillingCycle).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.ContractNumber).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Status });
            // 계약/청구 원장은 다른 재무 이력과 마찬가지로 Tenant 삭제 정책과 독립적으로 남아야 하므로 FK를 강제하지 않는다.
            e.HasOne<RateCard>().WithMany()
                .HasForeignKey(x => x.RateCardId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ContractLineItem>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.Property(x => x.BillingType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.UnitPriceOverrideExcludingVat).HasPrecision(18, 2);
            e.Property(x => x.IncludedQuantityOverride).HasPrecision(18, 4);
            e.Property(x => x.DiscountType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.DiscountValue).HasPrecision(18, 4);
            e.HasIndex(x => new { x.CustomerContractId, x.ProductCode, x.IsActive });
            e.HasOne(x => x.CustomerContract).WithMany(c => c.LineItems)
                .HasForeignKey(x => x.CustomerContractId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BillingPeriod>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            // "동일 계약·동일 기간 Invoice 중복 생성 금지"의 최종 DB 방어선.
            e.HasIndex(x => new { x.CustomerContractId, x.PeriodStartUtc }).IsUnique();
            e.HasOne(x => x.CustomerContract).WithMany()
                .HasForeignKey(x => x.CustomerContractId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Invoice>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.SubtotalExcludingVat).HasPrecision(18, 2);
            e.Property(x => x.VatAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalAmountIncludingVat).HasPrecision(18, 2);
            e.Property(x => x.PaidAmount).HasPrecision(18, 2);
            e.Property(x => x.OutstandingAmount).HasPrecision(18, 2);
            e.HasIndex(x => x.InvoiceNumber).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Status });
            // Voided invoice가 이력으로 남고 같은 기간에 새 Draft가 다시 생길 수 있어 non-unique.
            e.HasIndex(x => x.BillingPeriodId);
        });

        modelBuilder.Entity<InvoiceLineItem>(e =>
        {
            e.Property(x => x.LineType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.Property(x => x.UnitPriceExcludingVat).HasPrecision(18, 4);
            e.Property(x => x.LineAmountExcludingVat).HasPrecision(18, 2);
            e.Property(x => x.VatRate).HasPrecision(5, 4);
            e.Property(x => x.VatAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalAmountIncludingVat).HasPrecision(18, 2);
            e.HasIndex(x => x.InvoiceId);
            e.HasOne(x => x.Invoice).WithMany(i => i.LineItems)
                .HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PaymentRecord>(e =>
        {
            e.Property(x => x.PaymentMethod).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasIndex(x => x.InvoiceId);
            e.HasOne(x => x.Invoice).WithMany(i => i.Payments)
                .HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingAdjustment>(e =>
        {
            e.Property(x => x.AdjustmentType).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.AmountExcludingVat).HasPrecision(18, 2);
            e.Property(x => x.VatRate).HasPrecision(5, 4);
            e.HasIndex(x => x.TenantId);
            e.HasIndex(x => x.InvoiceId);
            e.HasOne(x => x.Invoice).WithMany()
                .HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingAlert>(e =>
        {
            e.Property(x => x.AlertType).HasConversion<string>().HasMaxLength(64);
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => new { x.TenantId, x.AlertType, x.DedupeKey });
        });
    }
}
