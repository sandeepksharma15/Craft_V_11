using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Craft.FieldDesk.Data.Migrations;

/// <inheritdoc />
public partial class _20270102163116_SubmissionReceipts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CraftOperationReceipts",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Fingerprint = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: false),
                Reference = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftOperationReceipts", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CraftOperationReceipts_ExpiresAt",
            table: "CraftOperationReceipts",
            column: "ExpiresAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CraftOperationReceipts");
    }
}
