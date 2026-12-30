using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftDesk.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261230000000_AccessHistory")]
public sealed class AccessHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The most recent entry is the assignment. Account deletion does not erase history.
        migrationBuilder.Sql("""
            CREATE TABLE AccessHistory (
                Revision INTEGER PRIMARY KEY AUTOINCREMENT,
                Scope TEXT NOT NULL,
                Account TEXT NOT NULL,
                Actor TEXT NOT NULL,
                PreviousRole TEXT NOT NULL,
                Role TEXT NOT NULL,
                ChangedUtc TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
            );
            CREATE INDEX IX_AccessHistory_Assignment ON AccessHistory (Scope, Account, Revision DESC);
            CREATE INDEX IX_AccessHistory_Recent ON AccessHistory (Scope, Revision DESC);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("AccessHistory");
}
