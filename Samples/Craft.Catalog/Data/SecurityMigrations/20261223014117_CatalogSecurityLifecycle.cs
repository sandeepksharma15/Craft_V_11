using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Craft.Catalog.Data.SecurityMigrations;

/// <inheritdoc />
public partial class _20261223014117_CatalogSecurityLifecycle : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CraftSecurityEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                OccurredAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                FamilyId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftSecurityEvents", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CraftSecurityEvents_OccurredAtUtcTicks",
            table: "CraftSecurityEvents",
            column: "OccurredAtUtcTicks");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CraftSecurityEvents");
    }
}
