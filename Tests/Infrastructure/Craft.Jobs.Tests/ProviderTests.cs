using Craft.Outbox;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Craft.Jobs.Tests;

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
    public async Task Provider_PreservesAtomicSchedulingDelayedEligibilityAndHandlerBusinessCommit(string provider)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string? connection = provider switch
        {
            "SqlServer" => GetSqlServerConnection(),
            "PostgreSql" => GetPostgreSqlConnection(),
            _ => null
        };

        await using JobFixture fixture = new(provider: provider, connection: connection);
        await using AsyncServiceScope setup = fixture.CreateScope();
        JobContext context = setup.ServiceProvider.GetRequiredService<JobContext>();
        await context.Database.EnsureDeletedAsync(token);
        await context.Database.EnsureCreatedAsync(token);

        try
        {
            await using (AsyncServiceScope producer = fixture.CreateScope())
            {
                JobContext db = producer.ServiceProvider.GetRequiredService<JobContext>();
                await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
                producer.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>().Schedule<SignalJob>();
                await db.SaveChangesAsync(token);
                await transaction.RollbackAsync(token);
            }

            Guid id;
            await using (AsyncServiceScope producer = fixture.CreateScope())
            {
                JobContext db = producer.ServiceProvider.GetRequiredService<JobContext>();
                id = producer.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>()
                    .Schedule<StoreOrderJob, TextArguments>(new("provider job"), fixture.Clock.GetUtcNow().AddSeconds(5));
                await db.SaveChangesAsync(token);
            }

            IJobWorker<JobContext> worker = fixture.Services.GetRequiredService<IJobWorker<JobContext>>();
            Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
            fixture.Clock.Advance(TimeSpan.FromSeconds(5));
            JobPollResult[] results = await Task.WhenAll(Task.Run(() => worker.RunOnceAsync(token), token),
                Task.Run(() => worker.RunOnceAsync(token), token));
            Assert.Equal(1, results.Sum(result => result.Delivery.Published));
            Assert.Equal(id.ToString(), (await context.Orders.SingleAsync(token)).Name);
            Assert.Empty(fixture.Probe.Invocations);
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
        connection.InitialCatalog = "craft_test_jobs";
        return connection.ConnectionString;
    }

    private static string GetPostgreSqlConnection()
    {
        NpgsqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL"));
        Assert.Equal("craft_test_jobs_postgresql", connection.Database);
        return connection.ConnectionString;
    }
}
