using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SiNan.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221070145_ConfigurationDomain : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "config");

        migrationBuilder.CreateTable(
            name: "items",
            schema: "config",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                Key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                Value = table.Column<string>(type: "text", nullable: false),
                Type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Comment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                LineNumber = table.Column<int>(type: "integer", nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_items", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "release_history",
            schema: "config",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                ReleaseId = table.Column<Guid>(type: "uuid", nullable: false),
                PreviousReleaseId = table.Column<Guid>(type: "uuid", nullable: true),
                Operation = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                OperationContext = table.Column<string>(type: "jsonb", nullable: false),
                Operator = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_release_history", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "releases",
            schema: "config",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                Version = table.Column<long>(type: "bigint", nullable: false),
                ReleaseKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                Comment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                ConfigurationsJson = table.Column<string>(type: "jsonb", nullable: true),
                Content = table.Column<string>(type: "text", nullable: true),
                Md5 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                IsAbandoned = table.Column<bool>(type: "boolean", nullable: false),
                PublishedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_releases", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "scopes",
            schema: "config",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Protocol = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                AppId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Environment = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                Cluster = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                NamespaceName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                NamespaceId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                Group = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                DataId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                Format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                DraftContent = table.Column<string>(type: "text", nullable: true),
                LatestVersion = table.Column<long>(type: "bigint", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_scopes", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "versions",
            schema: "config",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                Version = table.Column<long>(type: "bigint", nullable: false),
                Format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Content = table.Column<string>(type: "text", nullable: true),
                Md5 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Tag = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                Comment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ItemsJson = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_versions", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_items_ScopeId_Key",
            schema: "config",
            table: "items",
            columns: new[] { "ScopeId", "Key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_release_history_ScopeId_OccurredAt",
            schema: "config",
            table: "release_history",
            columns: new[] { "ScopeId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_releases_ReleaseKey",
            schema: "config",
            table: "releases",
            column: "ReleaseKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_releases_ScopeId_Version",
            schema: "config",
            table: "releases",
            columns: new[] { "ScopeId", "Version" });

        migrationBuilder.CreateIndex(
            name: "IX_scopes_AppId_Environment_Cluster_NamespaceName",
            schema: "config",
            table: "scopes",
            columns: new[] { "AppId", "Environment", "Cluster", "NamespaceName" },
            unique: true,
            filter: "\"Protocol\" = 'Apollo'");

        migrationBuilder.CreateIndex(
            name: "IX_scopes_NamespaceId_Group_DataId",
            schema: "config",
            table: "scopes",
            columns: new[] { "NamespaceId", "Group", "DataId" },
            unique: true,
            filter: "\"Protocol\" = 'Nacos'");

        migrationBuilder.CreateIndex(
            name: "IX_versions_ScopeId_Version",
            schema: "config",
            table: "versions",
            columns: new[] { "ScopeId", "Version" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "items",
            schema: "config");

        migrationBuilder.DropTable(
            name: "release_history",
            schema: "config");

        migrationBuilder.DropTable(
            name: "releases",
            schema: "config");

        migrationBuilder.DropTable(
            name: "scopes",
            schema: "config");

        migrationBuilder.DropTable(
            name: "versions",
            schema: "config");
    }
}
