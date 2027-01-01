using Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftModules.__Module__;

[DbContext(typeof(RecordsDb))]
[Migration("20260102000000_Create__Module__")]
public sealed class Create__Module__ : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
__Create__
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
__Drop__
    }
}
