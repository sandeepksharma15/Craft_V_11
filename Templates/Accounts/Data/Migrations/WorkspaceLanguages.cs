using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftDesk.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20270101000001_WorkspaceLanguages")]
public sealed class WorkspaceLanguages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE WorkspaceSettings ADD COLUMN Language TEXT NULL;");
        migrationBuilder.Sql("ALTER TABLE Appearance ADD COLUMN Language TEXT NULL;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE Appearance DROP COLUMN Language;");
        migrationBuilder.Sql("ALTER TABLE WorkspaceSettings DROP COLUMN Language;");
    }
}
