using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SiNan.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221064845_IdentityGovernanceAudit : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "identity");

        migrationBuilder.EnsureSchema(
            name: "audit");

        migrationBuilder.EnsureSchema(
            name: "governance");

        migrationBuilder.CreateTable(
            name: "access_keys",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                SecretHash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                Description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Enabled = table.Column<bool>(type: "boolean", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_access_keys", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "audit_entries",
            schema: "audit",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                ActorName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                OperationType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ResourceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ResourceId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                BeforeJson = table.Column<string>(type: "jsonb", nullable: true),
                AfterJson = table.Column<string>(type: "jsonb", nullable: true),
                Source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                TraceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Result = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                FailureReason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                RequestMethod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                RequestPath = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_audit_entries", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "resource_grants",
            schema: "governance",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                SubjectType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                ResourceType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ResourceId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Actions = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_resource_grants", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "roles",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                IsSystem = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_roles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "user_roles",
            schema: "identity",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                RoleId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_user_roles", x => new { x.UserId, x.RoleId });
            });

        migrationBuilder.CreateTable(
            name: "users",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Username = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                DisplayName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                PasswordHash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                Enabled = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "role_permissions",
            schema: "identity",
            columns: table => new
            {
                RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                PermissionCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_role_permissions", x => new { x.RoleId, x.PermissionCode });
                table.ForeignKey(
                    name: "FK_role_permissions_roles_RoleId",
                    column: x => x.RoleId,
                    principalSchema: "identity",
                    principalTable: "roles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_access_keys_Key",
            schema: "identity",
            table: "access_keys",
            column: "Key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_access_keys_UserId",
            schema: "identity",
            table: "access_keys",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_audit_entries_ActorId",
            schema: "audit",
            table: "audit_entries",
            column: "ActorId");

        migrationBuilder.CreateIndex(
            name: "IX_audit_entries_OccurredAt",
            schema: "audit",
            table: "audit_entries",
            column: "OccurredAt");

        migrationBuilder.CreateIndex(
            name: "IX_audit_entries_ResourceType_ResourceId",
            schema: "audit",
            table: "audit_entries",
            columns: new[] { "ResourceType", "ResourceId" });

        migrationBuilder.CreateIndex(
            name: "IX_resource_grants_ResourceType_ResourceId",
            schema: "governance",
            table: "resource_grants",
            columns: new[] { "ResourceType", "ResourceId" });

        migrationBuilder.CreateIndex(
            name: "IX_resource_grants_SubjectType_SubjectId",
            schema: "governance",
            table: "resource_grants",
            columns: new[] { "SubjectType", "SubjectId" });

        migrationBuilder.CreateIndex(
            name: "IX_roles_Name",
            schema: "identity",
            table: "roles",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_user_roles_RoleId",
            schema: "identity",
            table: "user_roles",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "IX_users_Username",
            schema: "identity",
            table: "users",
            column: "Username",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "access_keys",
            schema: "identity");

        migrationBuilder.DropTable(
            name: "audit_entries",
            schema: "audit");

        migrationBuilder.DropTable(
            name: "resource_grants",
            schema: "governance");

        migrationBuilder.DropTable(
            name: "role_permissions",
            schema: "identity");

        migrationBuilder.DropTable(
            name: "user_roles",
            schema: "identity");

        migrationBuilder.DropTable(
            name: "users",
            schema: "identity");

        migrationBuilder.DropTable(
            name: "roles",
            schema: "identity");
    }
}
