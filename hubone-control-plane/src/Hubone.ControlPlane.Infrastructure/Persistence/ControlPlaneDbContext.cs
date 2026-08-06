using Hubone.ControlPlane.Domain;
using Microsoft.EntityFrameworkCore;

namespace Hubone.ControlPlane.Infrastructure.Persistence;

public class ControlPlaneDbContext : DbContext
{
    public ControlPlaneDbContext(DbContextOptions<ControlPlaneDbContext> options) : base(options)
    {
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<EnrollmentToken> EnrollmentTokens => Set<EnrollmentToken>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<FeatureEntitlement> FeatureEntitlements => Set<FeatureEntitlement>();
    public DbSet<DeviceHeartbeat> DeviceHeartbeats => Set<DeviceHeartbeat>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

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
    }
}
