using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SiNan.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221113231_ApprovalRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "approval_requests",
            schema: "governance",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Operation = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                ResourceType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ResourceId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                PayloadJson = table.Column<string>(type: "text", nullable: false),
                RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                RequestedByName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Reason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                DecidedByName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                DecisionComment = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                ResultJson = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_approval_requests", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_approval_requests_ResourceType_ResourceId",
            schema: "governance",
            table: "approval_requests",
            columns: new[] { "ResourceType", "ResourceId" });

        migrationBuilder.CreateIndex(
            name: "IX_approval_requests_Status",
            schema: "governance",
            table: "approval_requests",
            column: "Status");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "approval_requests",
            schema: "governance");
    }
}
