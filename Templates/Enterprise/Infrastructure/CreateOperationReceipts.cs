using Craft.Idempotency;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure;

[DbContext(typeof(RecordsDb))]
[Migration("20260103000000_CreateOperationReceipts")]
public sealed class CreateOperationReceipts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.CreateOperationReceiptsV1();

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("CraftOperationReceipts");
}
