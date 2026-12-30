using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftDesk.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261230000001_WorkspaceTables")]
public sealed class WorkspaceTables : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE WorkspaceSettings (
                Scope TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                Announcement TEXT NOT NULL,
                Intake INTEGER NOT NULL,
                Revision INTEGER NOT NULL
            );
            CREATE TABLE Appearance (
                Scope TEXT NOT NULL,
                Account TEXT NOT NULL REFERENCES AspNetUsers(Id) ON DELETE CASCADE,
                Dark INTEGER NOT NULL,
                Compact INTEGER NOT NULL,
                PRIMARY KEY (Scope, Account)
            );
            CREATE TABLE WorkOrders (
                Number INTEGER PRIMARY KEY AUTOINCREMENT,
                Scope TEXT NOT NULL,
                Account TEXT NOT NULL REFERENCES AspNetUsers(Id) ON DELETE CASCADE,
                Subject TEXT NOT NULL,
                Team TEXT NOT NULL,
                Completed INTEGER NOT NULL DEFAULT 0,
                Revision INTEGER NOT NULL DEFAULT 1
            );
            CREATE INDEX IX_WorkOrders_Owner ON WorkOrders (Scope, Account, Number DESC);
            CREATE TABLE Inbox (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Scope TEXT NOT NULL,
                Account TEXT NOT NULL REFERENCES AspNetUsers(Id) ON DELETE CASCADE,
                Message TEXT NOT NULL,
                Seen INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX IX_Inbox_Owner ON Inbox (Scope, Account, Id DESC);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("DROP TABLE Inbox; DROP TABLE WorkOrders; DROP TABLE Appearance; DROP TABLE WorkspaceSettings;");
}
