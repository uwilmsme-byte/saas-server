using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Hubone.ControlPlane.Infrastructure.Persistence;

#nullable disable

namespace Hubone.ControlPlane.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
[DbContext(typeof(ControlPlaneDbContext))]
[Migration("20261231200000_AddChartAppReleaseMetadata")]
public partial class AddChartAppReleaseMetadata : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "CurrentChartAppVersion", table: "Devices", type: "text", nullable: true);
        migrationBuilder.AddColumn<byte[]>(name: "OriginalManifestBytes", table: "SoftwareReleases", type: "bytea", nullable: true);
        migrationBuilder.AddColumn<byte[]>(name: "OriginalSignatureBytes", table: "SoftwareReleases", type: "bytea", nullable: true);
        migrationBuilder.AddColumn<string>(name: "Commit", table: "SoftwareReleases", type: "text", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "MadeAtUtc", table: "SoftwareReleases", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<int>(name: "ServerLevel", table: "SoftwareReleases", type: "integer", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "CurrentChartAppVersion", table: "Devices");
        migrationBuilder.DropColumn(name: "OriginalManifestBytes", table: "SoftwareReleases");
        migrationBuilder.DropColumn(name: "OriginalSignatureBytes", table: "SoftwareReleases");
        migrationBuilder.DropColumn(name: "Commit", table: "SoftwareReleases");
        migrationBuilder.DropColumn(name: "MadeAtUtc", table: "SoftwareReleases");
        migrationBuilder.DropColumn(name: "ServerLevel", table: "SoftwareReleases");
    }
}
