using CraftDesk.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftModules.__Entity__;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261231000004_History___Entity__")]
public sealed class Upgrade__Entity__V3 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("""
            CREATE TABLE [Module___Entity___History] (
                Sequence INTEGER PRIMARY KEY,
                Scope TEXT NOT NULL,
                Account TEXT NOT NULL REFERENCES AspNetUsers(Id) ON DELETE CASCADE,
                Event TEXT NOT NULL CHECK(json_valid(Event))
            );
            CREATE INDEX [IX___Entity___History] ON [Module___Entity___History] (Scope,Account,Sequence);
            """);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("DROP TABLE [Module___Entity___History];");
}
