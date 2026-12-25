using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SiNan.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261225013504_EphemeralInstanceSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ephemeral_instance_snapshots",
            schema: "registry",
            columns: table => new
            {
                ServiceKey = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                InstanceId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Payload = table.Column<string>(type: "text", nullable: false),
                ExpiresAtUnixMs = table.Column<long>(type: "bigint", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ephemeral_instance_snapshots", x => new { x.ServiceKey, x.InstanceId });
            });

        migrationBuilder.CreateIndex(
            name: "IX_ephemeral_instance_snapshots_ExpiresAtUnixMs",
            schema: "registry",
            table: "ephemeral_instance_snapshots",
            column: "ExpiresAtUnixMs");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ephemeral_instance_snapshots",
            schema: "registry");
    }
}
