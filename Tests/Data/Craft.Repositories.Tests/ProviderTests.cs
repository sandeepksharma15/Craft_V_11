using Craft.Data;
using Craft.QuerySpec;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Craft.Repositories.Tests;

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
    public async Task Provider_UsesContextPipelineForRepositoryOperations(string provider)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        DbContextOptionsBuilder<ShopContext> options = new();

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
                Assert.Equal("craft_test_repositories_postgresql", connection.Database);
                _ = options.UseNpgsql(postgres);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(provider));
        }

        _ = options.UseCraftData(Fixture.Features());
        await using ShopContext db = new(options.Options);
        if (provider == "Sqlite")
            await db.Database.OpenConnectionAsync(token);
        _ = await db.Database.EnsureDeletedAsync(token);
        _ = await db.Database.EnsureCreatedAsync(token);
        try
        {
            DetailsRepository repository = new(db, Fixture.Limits);
            var row = await repository.AddAsync(new Product { Name = "product_100%", Details = [new Detail()] }, cancellationToken: token);
            Assert.True(row.Id > 0);
            _ = Assert.Single((await repository.GetAsync(row.Id, true, token))!.Details);
            Assert.Equal(1, (await repository.GetPagedListAsync(1, 10, cancellationToken: token)).Pagination.TotalCount);
            QueryPolicy<Product> policy = new QueryPolicy<Product>()
                .Allow("name", product => product.Name, true, FilterOperator.Like, FilterOperator.NotLike);
            QueryRequest request = new QueryBuilder<Product>()
                .Search("name", "p_od%")
                .Search("name", "missing%")
                .Search("name", "%!_100!%", 2, "!")
                .OrderBy("name")
                .Build();
            Query<Product> query = policy.Build(request).Value;
            QueryRepository<Product, int, ShopContext> queries = new(db, Fixture.Limits);
            Assert.Equal(row.Id, Assert.Single((await queries.PageAsync(query, product => product.Id,
                cancellationToken: token)).Items));
            Assert.Equal(1, await queries.CountAsync(query, token));
            Assert.False(await queries.AnyAsync(policy.Build(new QueryBuilder<Product>()
                .Where("name", "p%", FilterOperator.NotLike).Build()).Value, token));

            _ = await repository.DeleteAsync(row, cancellationToken: token);
            Assert.False(await queries.AnyAsync(query, token));
            Assert.False(await repository.AnyAsync(token));
            Assert.NotNull(await repository.LoadDeletedAsync(row.Id, true, token));
            _ = await repository.RestoreAsync(row, cancellationToken: token);
            Assert.True(await repository.AnyAsync(token));
            Assert.Equal(3, await db.Audits.CountAsync(token));
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            _ = await repository.AddAsync(new Product(), cancellationToken: token);
            await transaction.RollbackAsync(token);
            db.ChangeTracker.Clear();
            Assert.Equal(1, await repository.GetCountAsync(token));
            Assert.Equal(3, await db.Audits.CountAsync(token));
        }
        finally
        {
            _ = await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    #endregion Public Methods
}
