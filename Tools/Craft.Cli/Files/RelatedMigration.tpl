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
                Scope TEXT NOT NULL,
                Account TEXT NOT NULL REFERENCES AspNetUsers(Id) ON DELETE CASCADE,
                Id TEXT NOT NULL,
                Revision INTEGER NOT NULL,
                Document TEXT NOT NULL,
                PRIMARY KEY (Scope, Account, Id)
            );
            CREATE TABLE [Module___Entity___Links] (
                Scope TEXT NOT NULL,
                Account TEXT NOT NULL,
                Source TEXT NOT NULL,
                Field TEXT NOT NULL,
                Target TEXT NOT NULL,
                PRIMARY KEY (Scope, Account, Source, Field, Target),
                FOREIGN KEY (Scope, Account, Source) REFERENCES [Module___Entity__] ON DELETE CASCADE,
                FOREIGN KEY (Scope, Account, Target) REFERENCES [Module___Entity__] ON DELETE CASCADE
            );
            CREATE INDEX [IX___Entity___Target] ON [Module___Entity___Links] (Scope, Account, Target);
            """);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("DROP TABLE [Module___Entity___Links]; DROP TABLE [Module___Entity__];");
}
