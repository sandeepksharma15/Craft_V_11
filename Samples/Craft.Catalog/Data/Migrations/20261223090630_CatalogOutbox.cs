using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Craft.Catalog.Data.Migrations;

/// <inheritdoc />
public partial class _20261223090630_CatalogOutbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CraftOutbox",
            columns: table => new
            {
                EventId = table.Column<Guid>(type: "TEXT", nullable: false),
                EventType = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                OccurredOnUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                Payload = table.Column<string>(type: "TEXT", nullable: false),
                Partition = table.Column<string>(type: "TEXT", maxLength: 66, nullable: false),
                Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                AvailableOnUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                LeaseToken = table.Column<Guid>(type: "TEXT", nullable: true),
                LeaseUntilUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                PublishedOnUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                DeadLetteredOnUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftOutbox", x => x.EventId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CraftOutbox_Partition_PublishedOnUtc_DeadLetteredOnUtc_AvailableOnUtc",
            table: "CraftOutbox",
            columns: new[] { "Partition", "PublishedOnUtc", "DeadLetteredOnUtc", "AvailableOnUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CraftOutbox");
    }
}
