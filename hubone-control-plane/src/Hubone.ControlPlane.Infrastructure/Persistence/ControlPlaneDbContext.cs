using Hubone.ControlPlane.Domain;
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
            e.Property(x => x.UnitPrice).HasPrecision(18, 4);
            e.Property(x => x.MinimumBillableQuantity).HasPrecision(18, 4);
            e.HasIndex(x => new { x.RateCardId, x.ServiceCode }).IsUnique();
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
    }
}
