using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Craft.Catalog.Data.Migrations;

/// <inheritdoc />
public partial class _20261222062616_InitialCatalog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AuditTrails",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ArchiveAfterUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                ChangedProperties = table.Column<string>(type: "TEXT", nullable: false),
                CorrelationId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                EntityKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                EntityName = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                IsArchived = table.Column<bool>(type: "INTEGER", nullable: false),
                KeyValues = table.Column<string>(type: "TEXT", nullable: false),
                NewValues = table.Column<string>(type: "TEXT", nullable: true),
                OccurredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                OldValues = table.Column<string>(type: "TEXT", nullable: true),
                Operation = table.Column<int>(type: "INTEGER", nullable: false),
                TenantId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                UserId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditTrails", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Products",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Category = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                PriceInCents = table.Column<int>(type: "INTEGER", nullable: false),
                IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false),
                ConcurrencyStamp = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Products", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditTrails_EntityName_TenantId_EntityKey",
            table: "AuditTrails",
            columns: new[] { "EntityName", "TenantId", "EntityKey" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditTrails_IsArchived_ArchiveAfterUtc",
            table: "AuditTrails",
            columns: new[] { "IsArchived", "ArchiveAfterUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditTrails_OccurredAtUtc_Id",
            table: "AuditTrails",
            columns: new[] { "OccurredAtUtc", "Id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuditTrails");

        migrationBuilder.DropTable(
            name: "Products");
    }
}
