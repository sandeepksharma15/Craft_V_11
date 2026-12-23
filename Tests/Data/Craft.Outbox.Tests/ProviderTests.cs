using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Craft.Outbox.Tests;

public sealed class ProviderTests
{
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
    public async Task Provider_AtomicRollbackAndConcurrentWorkerClaims(string provider)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string? connection = provider switch
        {
            "SqlServer" => GetSqlServerConnection(),
            "PostgreSql" => GetPostgreSqlConnection(),
            _ => null
        };

        await using OutboxFixture fixture = new(provider, connection);
        await using AsyncServiceScope setup = fixture.CreateScope();
        OrdersContext context = setup.ServiceProvider.GetRequiredService<OrdersContext>();
        await context.Database.EnsureDeletedAsync(token);
        await context.Database.EnsureCreatedAsync(token);

        try
        {
            await using (AsyncServiceScope scope = fixture.CreateScope())
            {
                OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
                await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
                db.Add(new Order { Name = "rollback" });
                db.EnqueueOutbox(new OrderPlaced("rollback"));
                await db.SaveChangesAsync(token);
                await transaction.RollbackAsync(token);
            }

            await using (AsyncServiceScope scope = fixture.CreateScope())
            {
                OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
                for (int index = 0; index < 12; index++)
                {
                    string name = $"order-{index}";
                    db.Add(new Order { Name = name });
                    db.EnqueueOutbox(new OrderPlaced(name));
                }

                await db.SaveChangesAsync(token);
            }

            await using AsyncServiceScope workerA = fixture.CreateScope();
            await using AsyncServiceScope workerB = fixture.CreateScope();
            IOutboxDispatcher<OrdersContext> a = workerA.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
            IOutboxDispatcher<OrdersContext> b = workerB.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
            OutboxDispatchResult[] results = await Task.WhenAll(Task.Run(() => a.DispatchAsync(token), token),
                Task.Run(() => b.DispatchAsync(token), token));
            Assert.Equal(12, results.Sum(result => result.Published));
            Assert.Equal(12, fixture.Publisher.Messages.Select(message => message.EventId).Distinct().Count());
            Assert.Equal(12, fixture.Publisher.Messages.Count);
            Assert.Equal(12, await context.Orders.CountAsync(token));
            Assert.Equal(0, (await a.DispatchAsync(token)).Published);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private static string GetSqlServerConnection()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable("CRAFT_TEST_SQLSERVER"));
        Assert.StartsWith("craft_test_", connection.InitialCatalog);
        connection.InitialCatalog = "craft_test_outbox";
        return connection.ConnectionString;
    }

    private static string GetPostgreSqlConnection()
    {
        NpgsqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL"));
        Assert.Equal("craft_test_outbox_postgresql", connection.Database);
        return connection.ConnectionString;
    }
}
