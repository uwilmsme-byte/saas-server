using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hubone.ControlPlane.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportDiagnostics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DiagnosticBundleAccessLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DiagnosticBundleId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<string>(type: "text", nullable: false),
                    Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IpAddressHash = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiagnosticBundleAccessLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DiagnosticBundles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DiagnosticRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileCode = table.Column<string>(type: "text", nullable: false),
                    StorageObjectKey = table.Column<string>(type: "text", nullable: false),
                    Sha256 = table.Column<string>(type: "text", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    EncryptionMode = table.Column<string>(type: "text", nullable: false),
                    RedactionPolicyVersion = table.Column<string>(type: "text", nullable: false),
                    RedactionSummaryJson = table.Column<string>(type: "text", nullable: true),
                    BundleManifestJson = table.Column<string>(type: "text", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RetentionUntilUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiagnosticBundles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DiagnosticProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileCode = table.Column<string>(type: "text", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    DefaultRetentionDays = table.Column<int>(type: "integer", nullable: false),
                    MaxRetentionDays = table.Column<int>(type: "integer", nullable: false),
                    MaxBundleSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    RequiresClinicApproval = table.Column<bool>(type: "boolean", nullable: false),
                    AllowedCollectorsJson = table.Column<string>(type: "text", nullable: false),
                    RedactionPolicyVersion = table.Column<string>(type: "text", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiagnosticProfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DiagnosticRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedByAdminId = table.Column<string>(type: "text", nullable: false),
                    ProfileCode = table.Column<string>(type: "text", nullable: false),
                    ReasonCode = table.Column<string>(type: "text", nullable: true),
                    MessageToClinic = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClinicDecisionAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClinicDecisionBy = table.Column<string>(type: "text", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FailureCode = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiagnosticRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RemoteActionRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActionCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestedByAdminId = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ParametersJson = table.Column<string>(type: "text", nullable: true),
                    ResultJson = table.Column<string>(type: "text", nullable: true),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClinicDecisionAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClinicDecisionBy = table.Column<string>(type: "text", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FailureCode = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RemoteActionRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportAlerts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    DiagnosticRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    RemoteActionRequestId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_SupportAlerts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBundleAccessLogs_DiagnosticBundleId_CreatedAtUtc",
                table: "DiagnosticBundleAccessLogs",
                columns: new[] { "DiagnosticBundleId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBundles_DiagnosticRequestId",
                table: "DiagnosticBundles",
                column: "DiagnosticRequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBundles_RetentionUntilUtc",
                table: "DiagnosticBundles",
                column: "RetentionUntilUtc");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBundles_StorageObjectKey",
                table: "DiagnosticBundles",
                column: "StorageObjectKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticBundles_TenantId_Status",
                table: "DiagnosticBundles",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticProfiles_ProfileCode",
                table: "DiagnosticProfiles",
                column: "ProfileCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticRequests_ExpiresAtUtc",
                table: "DiagnosticRequests",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticRequests_TenantId_DeviceId_Status",
                table: "DiagnosticRequests",
                columns: new[] { "TenantId", "DeviceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_RemoteActionRequests_ExpiresAtUtc",
                table: "RemoteActionRequests",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_RemoteActionRequests_TenantId_DeviceId_Status",
                table: "RemoteActionRequests",
                columns: new[] { "TenantId", "DeviceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportAlerts_TenantId_DeviceId_AlertType_DedupeKey",
                table: "SupportAlerts",
                columns: new[] { "TenantId", "DeviceId", "AlertType", "DedupeKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DiagnosticBundleAccessLogs");

            migrationBuilder.DropTable(
                name: "DiagnosticBundles");

            migrationBuilder.DropTable(
                name: "DiagnosticProfiles");

            migrationBuilder.DropTable(
                name: "DiagnosticRequests");

            migrationBuilder.DropTable(
                name: "RemoteActionRequests");

            migrationBuilder.DropTable(
                name: "SupportAlerts");
        }
    }
}
