using CraftWorkspace.Operations;
using Npgsql;

namespace Craft.AI.Tests;

public sealed class LedgerTests
{
    [Fact]
    public async Task ConcurrentHostsShareOneDailyLimit()
    {
        string? connection = Environment.GetEnvironmentVariable("CRAFT_AI_POSTGRESQL");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Use a disposable PostgreSQL database.");
        CancellationToken token = TestContext.Current.CancellationToken;
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(connection!);
        await using NpgsqlCommand setup = source.CreateCommand(PostgreSqlAiLedger.SchemaSql);
        await setup.ExecuteNonQueryAsync(token);
        AiAccount account = new(Guid.NewGuid().ToString("N"), "Sam", DateOnly.FromDateTime(DateTime.UtcNow));

        async Task<bool> AttemptAsync(int attempt)
        {
            var worker = new PostgreSqlAiLedger(source);
            try
            {
                await worker.ReserveAsync(account, 10, 3, token);
                await worker.CompleteAsync(account, 4, false);
                return true;
            }
            catch (AiBudgetExceededException)
            {
                return false;
            }
        }

        bool[] results = await Task.WhenAll(Enumerable.Range(0, 12).Select(AttemptAsync));
        Assert.Equal(3, results.Count(allowed => allowed));
        var other = new PostgreSqlAiLedger(source);
        await other.ReserveAsync(account with { Scope = account.Scope + "2" }, 10, 3, token);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => other.PruneAsync(account.Day.AddDays(1), token));
    }
}
