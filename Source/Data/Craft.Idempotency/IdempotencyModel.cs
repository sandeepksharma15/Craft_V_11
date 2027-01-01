using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Craft.Idempotency;

internal sealed class OperationReceipt
{
    public required string Id { get; init; }
    public required string Fingerprint { get; init; }
    public required long ExpiresAt { get; set; }
    public string Reference { get; set; } = "";
}

public static class IdempotencyModel
{
    public static void AddOperationReceipts(this ModelBuilder model)
    {
        var receipt = model.Entity<OperationReceipt>();
        receipt.ToTable("CraftOperationReceipts");
        receipt.HasKey(row => row.Id);
        receipt.Property(row => row.Id).HasMaxLength(64);
        receipt.Property(row => row.Fingerprint).HasMaxLength(64);
        receipt.Property(row => row.Reference).HasMaxLength(256);
        receipt.HasIndex(row => row.ExpiresAt);
    }

    public static void CreateOperationReceiptsV1(this MigrationBuilder migration)
    {
        migration.CreateTable("CraftOperationReceipts", table => new
        {
            Id = table.Column<string>(maxLength: 64, nullable: false),
            Fingerprint = table.Column<string>(maxLength: 64, nullable: false),
            Reference = table.Column<string>(maxLength: 256, nullable: false),
            ExpiresAt = table.Column<long>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_CraftOperationReceipts", row => row.Id));
        migration.CreateIndex("IX_CraftOperationReceipts_ExpiresAt", "CraftOperationReceipts", "ExpiresAt");
    }
}
