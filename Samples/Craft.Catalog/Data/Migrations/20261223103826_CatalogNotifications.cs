using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Craft.Catalog.Data.Migrations;

/// <inheritdoc />
public partial class _20261223103826_CatalogNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CraftNotificationPreferences",
            columns: table => new
            {
                Partition = table.Column<string>(type: "TEXT", maxLength: 66, nullable: false),
                Recipient = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                EnabledChannels = table.Column<int>(type: "INTEGER", nullable: false),
                MinimumPriority = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftNotificationPreferences", x => new { x.Partition, x.Recipient, x.Category });
            });

        migrationBuilder.CreateTable(
            name: "CraftNotifications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DeliveryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Partition = table.Column<string>(type: "TEXT", maxLength: 66, nullable: false),
                Recipient = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                Message = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                Type = table.Column<int>(type: "INTEGER", nullable: false),
                Priority = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedOnUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                ReadOnUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                DismissedOnUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CraftNotifications", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CraftNotifications_Partition_Recipient_DismissedOnUtc_ReadOnUtc_CreatedOnUtc",
            table: "CraftNotifications",
            columns: new[] { "Partition", "Recipient", "DismissedOnUtc", "ReadOnUtc", "CreatedOnUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CraftNotificationPreferences");

        migrationBuilder.DropTable(
            name: "CraftNotifications");
    }
}
