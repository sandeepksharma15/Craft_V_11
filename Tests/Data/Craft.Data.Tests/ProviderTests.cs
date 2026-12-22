using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Craft.Data.Tests;

public class ProviderTests
{
    #region Private Methods

    private static string GetConnection(string variable)
    {
        string? connection = Environment.GetEnvironmentVariable(variable);

        return string.IsNullOrWhiteSpace(connection)
            ? throw new InvalidOperationException($"{variable} must point to a disposable test database.")
            : connection;
    }

    #endregion Private Methods

    #region Public Methods

    public static TheoryData<string> Providers()
    {
        TheoryData<string> providers = ["Sqlite"];

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_SQLSERVER")))
            providers.Add("SqlServer");

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL"))
            || Environment.GetEnvironmentVariable("CRAFT_REQUIRE_POSTGRESQL") == "1")
            providers.Add("PostgreSql");

        return providers;
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Provider_PersistsFiltersConcurrencyAndAtomicAudit(string provider)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        DbContextOptionsBuilder<DataContext> options = new();

        switch (provider)
        {
            case "Sqlite":
                _ = options.UseSqlite("Data Source=:memory:");
                break;

            case "SqlServer":
                string sqlServer = GetConnection("CRAFT_TEST_SQLSERVER");
                Assert.StartsWith("craft_test_", new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sqlServer).InitialCatalog);
                _ = options.UseSqlServer(sqlServer);
                break;

            case "PostgreSql":
                string postgres = GetConnection("CRAFT_TEST_POSTGRESQL");
                NpgsqlConnectionStringBuilder connection = [with(postgres)];
                Assert.Equal("craft_test_data_postgresql", connection.Database);
                _ = options.UseNpgsql(postgres);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(provider));
        }

        _ = options.UseCraftData(DataFixture.Features("tenant"));
        await using DataContext db = new(options.Options);
        if (provider == "Sqlite")
            await db.Database.OpenConnectionAsync(token);
        _ = await db.Database.EnsureDeletedAsync(token);
        _ = await db.Database.EnsureCreatedAsync(token);
        try
        {
            Document entity = new();
            _ = db.Add(entity);
            _ = await db.SaveChangesAsync(token);
            Assert.True(entity.Id > 0);
            _ = db.Remove(entity);
            _ = await db.SaveChangesAsync(token);
            db.ChangeTracker.Clear();
            Assert.Empty(await db.Documents.ToListAsync(token));
            _ = Assert.Single(await db.Documents.IncludeDeleted().ToListAsync(token));
            Assert.Equal(2, await db.AuditTrails.CountAsync(token));
            var row = await db.Documents.IncludeDeleted().SingleAsync(token);
            db.Restore(row);
            _ = await db.SaveChangesAsync(token);
            Assert.Equal(3, row.Version);
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            _ = db.Add(new Document());
            _ = await db.SaveChangesAsync(token);
            await transaction.RollbackAsync(token);
            db.ChangeTracker.Clear();
            _ = Assert.Single(await db.Documents.ToListAsync(token));
            Assert.Equal(3, await db.AuditTrails.CountAsync(token));

            DbContextOptionsBuilder<DataContext> otherOptions = new(options.Options);
            if (provider == "Sqlite")
                otherOptions.UseSqlite(db.Database.GetDbConnection());

            otherOptions.UseCraftData(DataFixture.Features("other"));
            await using DataContext other = new(otherOptions.Options);
            Assert.Empty(await other.Documents.IncludeDeleted().ToListAsync(token));
            other.Add(new Document());
            await other.SaveChangesAsync(token);
            Assert.Single(await other.Documents.ToListAsync(token));
            Assert.Equal(entity.Id, (await db.Documents.SingleAsync(token)).Id);
        }
        finally
        {
            _ = await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    #endregion Public Methods
}
