using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SiNan.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261225020901_MultiStepApprovals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Decisions",
            schema: "governance",
            table: "approval_requests",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "RequiredApprovals",
            schema: "governance",
            table: "approval_requests",
            type: "integer",
            nullable: false,
            defaultValue: 1);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Decisions",
            schema: "governance",
            table: "approval_requests");

        migrationBuilder.DropColumn(
            name: "RequiredApprovals",
            schema: "governance",
            table: "approval_requests");
    }
}
