using CraftDesk.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftModules.__Entity__;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261230000002_Module___Entity__")]
public sealed class Create__Entity__ : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("""
            CREATE TABLE [Module___Entity__] (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Scope TEXT NOT NULL,
                Account TEXT NOT NULL REFERENCES AspNetUsers(Id) ON DELETE CASCADE,
                Revision INTEGER NOT NULL DEFAULT 1,
__SqlColumns__
            );
            CREATE INDEX [IX_Module___Entity___Owner] ON [Module___Entity__] (Scope, Account, Id);
            """);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("DROP TABLE [Module___Entity__];");
}
