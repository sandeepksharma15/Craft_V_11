using CraftDesk.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftModules.__Entity__;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261231000003_Indexed___Entity__")]
public sealed class Upgrade__Entity__V2 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("""
            UPDATE [Module___Entity__] SET Document=json_set(Document,'$.SchemaVersion',2)
                WHERE json_extract(Document,'$.SchemaVersion') IS NULL OR json_extract(Document,'$.SchemaVersion')=1;
            ALTER TABLE [Module___Entity__] ADD COLUMN Kind TEXT GENERATED ALWAYS AS (json_extract(Document,'$.Table'))
                VIRTUAL NOT NULL CHECK (json_extract(Document,'$.SchemaVersion') IS 2);
            ALTER TABLE [Module___Entity__] ADD COLUMN Caption TEXT GENERATED ALWAYS AS (json_extract(Document,'$.Label')) VIRTUAL NOT NULL;
            ALTER TABLE [Module___Entity__] ADD COLUMN Removed INTEGER GENERATED ALWAYS AS (json_extract(Document,'$.Deleted') IS NOT NULL) VIRTUAL;
            ALTER TABLE [Module___Entity__] ADD COLUMN Depot TEXT GENERATED ALWAYS AS (json_extract(Document,'$.Values.Warehouse')) VIRTUAL;
            CREATE INDEX [IX___Entity___Page] ON [Module___Entity__] (Scope,Account,Kind,Removed,Caption COLLATE NOCASE,Id);
            CREATE INDEX [IX___Entity___Stock] ON [Module___Entity__] (Scope,Account,Kind,Removed,
                json_extract(Document,'$.Values.Product') || ',' || json_extract(Document,'$.Values.Warehouse'));
            CREATE TABLE [Module___Entity___Grants] (
                Scope TEXT NOT NULL, Account TEXT NOT NULL, Warehouse TEXT NOT NULL,
                Member TEXT NOT NULL REFERENCES AspNetUsers(Id) ON DELETE CASCADE,
                Permission TEXT NOT NULL CHECK(Permission IN ('read','adjust')),
                PRIMARY KEY(Scope,Account,Warehouse,Member),
                FOREIGN KEY(Scope,Account,Warehouse) REFERENCES [Module___Entity__] ON DELETE CASCADE
            );
            CREATE INDEX [IX___Entity___Members] ON [Module___Entity___Grants] (Scope,Account,Member,Warehouse);
            """);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("""
            DROP TABLE [Module___Entity___Grants];
            DROP INDEX [IX___Entity___Stock];
            DROP INDEX [IX___Entity___Page];
            ALTER TABLE [Module___Entity__] DROP COLUMN Depot;
            ALTER TABLE [Module___Entity__] DROP COLUMN Removed;
            ALTER TABLE [Module___Entity__] DROP COLUMN Caption;
            ALTER TABLE [Module___Entity__] DROP COLUMN Kind;
            UPDATE [Module___Entity__] SET Document=json_remove(Document,'$.SchemaVersion');
            """);
}
