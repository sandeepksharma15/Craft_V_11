using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Craft.Catalog.Data.Migrations;

/// <inheritdoc />
public partial class _20261222100508_CatalogTenancy : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "TenantId",
            table: "Products",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.CreateIndex(
            name: "IX_Products_TenantId",
            table: "Products",
            column: "TenantId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Products_TenantId",
            table: "Products");

        migrationBuilder.DropColumn(
            name: "TenantId",
            table: "Products");
    }
}
