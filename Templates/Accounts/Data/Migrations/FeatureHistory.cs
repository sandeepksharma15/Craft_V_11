using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftDesk.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20270101000002_FeatureHistory")]
public sealed class FeatureHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE FeatureHistory (
                Revision INTEGER PRIMARY KEY AUTOINCREMENT,
                Scope TEXT NOT NULL,
                Code TEXT NOT NULL,
                Percentage INTEGER NULL CHECK (Percentage BETWEEN 0 AND 100),
                Actor TEXT NOT NULL,
                ChangedUtc TEXT NOT NULL
            );
            CREATE INDEX IX_FeatureHistory_Scope ON FeatureHistory (Scope, Code, Revision DESC);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("FeatureHistory");
}
