using Craft.Idempotency;
using Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Infrastructure;

public sealed class RecordsDb(DbContextOptions<RecordsDb> options) : DbContext(options)
{
    public DbSet<BusinessRecord> Records => Set<BusinessRecord>();

    public static bool IsForeignKeyConflict(DbUpdateException error)
        => error.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 787 }
            or Microsoft.Data.SqlClient.SqlException { Number: 547 }
            or Npgsql.PostgresException { SqlState: "23503" };

    public static void Configure(DbContextOptionsBuilder options, string provider, string connection)
    {
        switch (provider)
        {
            case "SqlServer":
                options.UseSqlServer(connection);
                break;
            case "PostgreSQL":
                options.UseNpgsql(connection);
                break;
            case "Sqlite":
                options.UseSqlite(connection);
                break;
            default:
                throw new ArgumentException("Use SqlServer, PostgreSQL or Sqlite.");
        }
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.AddOperationReceipts();
        model.ApplyConfigurationsFromAssembly(typeof(RecordsDb).Assembly);
        var row = model.Entity<BusinessRecord>();
        row.Property(x => x.Id).ValueGeneratedNever();
        row.Property(x => x.Module).HasMaxLength(48);
        row.Property(x => x.Scope).HasMaxLength(100);
        row.Property(x => x.Account).HasMaxLength(128);
        row.Property(x => x.Name).HasMaxLength(100);
        row.Property(x => x.Category).HasMaxLength(60);
        row.Property(x => x.Revision).IsConcurrencyToken();
        row.HasIndex(x => new { x.Scope, x.Account, x.Module, x.Id });
    }
}

[DbContext(typeof(RecordsDb))]
[Migration("20260101000000_CreateRecords")]
public sealed class CreateRecords : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("Records", table => new
        {
            Id = table.Column<long>(nullable: false),
            Module = table.Column<string>(maxLength: 48, nullable: false),
            Scope = table.Column<string>(maxLength: 100, nullable: false),
            Account = table.Column<string>(maxLength: 128, nullable: false),
            Name = table.Column<string>(maxLength: 100, nullable: false),
            Category = table.Column<string>(maxLength: 60, nullable: false),
            PriceCents = table.Column<long>(nullable: false),
            Active = table.Column<bool>(nullable: false),
            Revision = table.Column<long>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_Records", x => x.Id));
        migrationBuilder.CreateIndex("IX_Records_Scope_Account_Module_Id", "Records", ["Scope", "Account", "Module", "Id"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("Records");
}
