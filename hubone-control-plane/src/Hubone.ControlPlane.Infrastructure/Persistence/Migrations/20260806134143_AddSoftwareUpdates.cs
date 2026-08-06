using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hubone.ControlPlane.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSoftwareUpdates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DeviceUpdateAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromVersion = table.Column<string>(type: "text", nullable: true),
                    TargetVersion = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RollbackReason = table.Column<string>(type: "text", nullable: true),
                    ErrorCode = table.Column<string>(type: "text", nullable: true),
                    ErrorMessageSafe = table.Column<string>(type: "text", nullable: true),
                    DiagnosticsBundleId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceUpdateAttempts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeviceUpdateCommands",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommandType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedBy = table.Column<string>(type: "text", nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeliveredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResultSafe = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceUpdateCommands", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SoftwareReleases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Product = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<string>(type: "text", nullable: false),
                    Channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReleaseNotes = table.Column<string>(type: "text", nullable: true),
                    ArtifactUrl = table.Column<string>(type: "text", nullable: false),
                    ArtifactSha256 = table.Column<string>(type: "text", nullable: false),
                    ArtifactSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ManifestJson = table.Column<string>(type: "text", nullable: false),
                    SignatureBase64 = table.Column<string>(type: "text", nullable: false),
                    MinimumSupportedVersion = table.Column<string>(type: "text", nullable: true),
                    IsRollbackCompatible = table.Column<bool>(type: "boolean", nullable: false),
                    MinimumDatabaseSchemaVersion = table.Column<int>(type: "integer", nullable: false),
                    MaximumDatabaseSchemaVersion = table.Column<int>(type: "integer", nullable: false),
                    HealthCheckTimeoutSeconds = table.Column<int>(type: "integer", nullable: false),
                    HealthCheckRequiredEndpointsCsv = table.Column<string>(type: "text", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SoftwareReleases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UpdateAlerts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    DeviceUpdateAttemptId = table.Column<Guid>(type: "uuid", nullable: true),
                    AlertType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Severity = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DedupeKey = table.Column<string>(type: "text", nullable: true),
                    Message = table.Column<string>(type: "text", nullable: false),
                    MetadataJson = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Acknowledged = table.Column<bool>(type: "boolean", nullable: false),
                    AcknowledgedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UpdateAlerts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UpdateRings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UpdateRings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Deployments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReleaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedBy = table.Column<string>(type: "text", nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ScheduledAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Deployments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Deployments_SoftwareReleases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "SoftwareReleases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeviceUpdatePolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdateRingId = table.Column<Guid>(type: "uuid", nullable: false),
                    AutoUpdateEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    MaintenanceWindowStartLocalTime = table.Column<string>(type: "text", nullable: false),
                    MaintenanceWindowEndLocalTime = table.Column<string>(type: "text", nullable: false),
                    AllowedDaysOfWeekCsv = table.Column<string>(type: "text", nullable: false),
                    RequireManualApproval = table.Column<bool>(type: "boolean", nullable: false),
                    MaxDeferralDays = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceUpdatePolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeviceUpdatePolicies_UpdateRings_UpdateRingId",
                        column: x => x.UpdateRingId,
                        principalTable: "UpdateRings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Deployments_ReleaseId",
                table: "Deployments",
                column: "ReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_Deployments_TargetType_TargetId_Status",
                table: "Deployments",
                columns: new[] { "TargetType", "TargetId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceUpdateAttempts_DeploymentId_DeviceId",
                table: "DeviceUpdateAttempts",
                columns: new[] { "DeploymentId", "DeviceId" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceUpdateAttempts_DeviceId_Status",
                table: "DeviceUpdateAttempts",
                columns: new[] { "DeviceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceUpdateCommands_DeviceId_Status",
                table: "DeviceUpdateCommands",
                columns: new[] { "DeviceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceUpdatePolicies_DeviceId",
                table: "DeviceUpdatePolicies",
                column: "DeviceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceUpdatePolicies_UpdateRingId",
                table: "DeviceUpdatePolicies",
                column: "UpdateRingId");

            migrationBuilder.CreateIndex(
                name: "IX_SoftwareReleases_Product_Channel_Status",
                table: "SoftwareReleases",
                columns: new[] { "Product", "Channel", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_SoftwareReleases_Product_Version",
                table: "SoftwareReleases",
                columns: new[] { "Product", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UpdateAlerts_TenantId_DeviceId_AlertType_DedupeKey",
                table: "UpdateAlerts",
                columns: new[] { "TenantId", "DeviceId", "AlertType", "DedupeKey" });

            migrationBuilder.CreateIndex(
                name: "IX_UpdateRings_Name",
                table: "UpdateRings",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Deployments");

            migrationBuilder.DropTable(
                name: "DeviceUpdateAttempts");

            migrationBuilder.DropTable(
                name: "DeviceUpdateCommands");

            migrationBuilder.DropTable(
                name: "DeviceUpdatePolicies");

            migrationBuilder.DropTable(
                name: "UpdateAlerts");

            migrationBuilder.DropTable(
                name: "SoftwareReleases");

            migrationBuilder.DropTable(
                name: "UpdateRings");
        }
    }
}
