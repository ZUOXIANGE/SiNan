using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SiNan.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221071620_ApolloGrayAndPublicNamespaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsPublic",
            schema: "config",
            table: "scopes",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "BranchName",
            schema: "config",
            table: "releases",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "gray_rules",
            schema: "config",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                BranchName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                RulesJson = table.Column<string>(type: "jsonb", nullable: false),
                ReleaseId = table.Column<Guid>(type: "uuid", nullable: true),
                BranchStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_gray_rules", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_gray_rules_ScopeId_BranchName",
            schema: "config",
            table: "gray_rules",
            columns: new[] { "ScopeId", "BranchName" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "gray_rules",
            schema: "config");

        migrationBuilder.DropColumn(
            name: "IsPublic",
            schema: "config",
            table: "scopes");

        migrationBuilder.DropColumn(
            name: "BranchName",
            schema: "config",
            table: "releases");
    }
}
