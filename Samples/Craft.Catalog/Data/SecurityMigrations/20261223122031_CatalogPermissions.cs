using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Craft.Catalog.Data.SecurityMigrations;

/// <inheritdoc />
public partial class _20261223122031_CatalogPermissions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "AuthorizationEpoch",
            table: "CraftTenantMemberships",
            type: "TEXT",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.CreateTable(
            name: "CraftAuthorizationAudit",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                OccurredAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                Actor = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                Partition = table.Column<string>(type: "TEXT", maxLength: 66, nullable: false),
                Operation = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                Target = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                Details = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftAuthorizationAudit", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CraftAuthorizationRevisions",
            columns: table => new
            {
                Partition = table.Column<string>(type: "TEXT", maxLength: 66, nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftAuthorizationRevisions", x => x.Partition);
            });

        migrationBuilder.CreateTable(
            name: "CraftAuthorizationState",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false),
                CatalogVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftAuthorizationState", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CraftPermissionDefinitions",
            columns: table => new
            {
                Code = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Group = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                Scopes = table.Column<int>(type: "INTEGER", nullable: false),
                Delegable = table.Column<bool>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftPermissionDefinitions", x => x.Code);
            });

        migrationBuilder.CreateTable(
            name: "CraftRoles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Code = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Scope = table.Column<int>(type: "INTEGER", nullable: false),
                Owner = table.Column<string>(type: "TEXT", maxLength: 66, nullable: false),
                IsCustom = table.Column<bool>(type: "INTEGER", nullable: false),
                Delegable = table.Column<bool>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftRoles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CraftGlobalRoleAssignments",
            columns: table => new
            {
                UserId = table.Column<long>(type: "INTEGER", nullable: false),
                Scope = table.Column<int>(type: "INTEGER", nullable: false),
                RoleId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftGlobalRoleAssignments", x => new { x.UserId, x.Scope, x.RoleId });
                table.ForeignKey(
                    name: "FK_CraftGlobalRoleAssignments_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CraftGlobalRoleAssignments_CraftRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "CraftRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CraftRolePermissions",
            columns: table => new
            {
                RoleId = table.Column<Guid>(type: "TEXT", nullable: false),
                Code = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftRolePermissions", x => new { x.RoleId, x.Code });
                table.ForeignKey(
                    name: "FK_CraftRolePermissions_CraftPermissionDefinitions_Code",
                    column: x => x.Code,
                    principalTable: "CraftPermissionDefinitions",
                    principalColumn: "Code",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CraftRolePermissions_CraftRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "CraftRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CraftTenantRoleAssignments",
            columns: table => new
            {
                UserId = table.Column<long>(type: "INTEGER", nullable: false),
                TenantId = table.Column<long>(type: "INTEGER", nullable: false),
                RoleId = table.Column<Guid>(type: "TEXT", nullable: false),
                MembershipEpoch = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftTenantRoleAssignments", x => new { x.UserId, x.TenantId, x.RoleId });
                table.ForeignKey(
                    name: "FK_CraftTenantRoleAssignments_CraftRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "CraftRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CraftTenantRoleAssignments_CraftTenantMemberships_UserId_TenantId",
                    columns: x => new { x.UserId, x.TenantId },
                    principalTable: "CraftTenantMemberships",
                    principalColumns: new[] { "UserId", "TenantId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CraftAuthorizationAudit_Partition_OccurredAtUtcTicks",
            table: "CraftAuthorizationAudit",
            columns: new[] { "Partition", "OccurredAtUtcTicks" });

        migrationBuilder.CreateIndex(
            name: "IX_CraftGlobalRoleAssignments_RoleId",
            table: "CraftGlobalRoleAssignments",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "IX_CraftRolePermissions_Code",
            table: "CraftRolePermissions",
            column: "Code");

        migrationBuilder.CreateIndex(
            name: "IX_CraftRoles_Scope_Owner_Code",
            table: "CraftRoles",
            columns: new[] { "Scope", "Owner", "Code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CraftTenantRoleAssignments_RoleId",
            table: "CraftTenantRoleAssignments",
            column: "RoleId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CraftAuthorizationAudit");

        migrationBuilder.DropTable(
            name: "CraftAuthorizationRevisions");

        migrationBuilder.DropTable(
            name: "CraftAuthorizationState");

        migrationBuilder.DropTable(
            name: "CraftGlobalRoleAssignments");

        migrationBuilder.DropTable(
            name: "CraftRolePermissions");

        migrationBuilder.DropTable(
            name: "CraftTenantRoleAssignments");

        migrationBuilder.DropTable(
            name: "CraftPermissionDefinitions");

        migrationBuilder.DropTable(
            name: "CraftRoles");

        migrationBuilder.DropColumn(
            name: "AuthorizationEpoch",
            table: "CraftTenantMemberships");
    }
}
