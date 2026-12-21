using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SiNan.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221074111_RegistryDomain : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "registry");

        migrationBuilder.CreateTable(
            name: "instances",
            schema: "registry",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ServiceId = table.Column<Guid>(type: "uuid", nullable: false),
                Ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Port = table.Column<int>(type: "integer", nullable: false),
                Weight = table.Column<double>(type: "double precision", nullable: false),
                Healthy = table.Column<bool>(type: "boolean", nullable: false),
                Enabled = table.Column<bool>(type: "boolean", nullable: false),
                Ephemeral = table.Column<bool>(type: "boolean", nullable: false),
                ClusterName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                Metadata = table.Column<string>(type: "jsonb", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_instances", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "services",
            schema: "registry",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                NamespaceId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                GroupName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                ServiceName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                IsEphemeral = table.Column<bool>(type: "boolean", nullable: false),
                ProtectionThreshold = table.Column<double>(type: "double precision", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_services", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_instances_ServiceId",
            schema: "registry",
            table: "instances",
            column: "ServiceId");

        migrationBuilder.CreateIndex(
            name: "IX_instances_ServiceId_Ip_Port_ClusterName",
            schema: "registry",
            table: "instances",
            columns: new[] { "ServiceId", "Ip", "Port", "ClusterName" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_services_NamespaceId_GroupName_ServiceName",
            schema: "registry",
            table: "services",
            columns: new[] { "NamespaceId", "GroupName", "ServiceName" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "instances",
            schema: "registry");

        migrationBuilder.DropTable(
            name: "services",
            schema: "registry");
    }
}
