using Craft.AI;
using Npgsql;

namespace CraftWorkspace.Operations;

/// <summary>Use a shared Npgsql 11 data source on the writer and apply SchemaSql during deployment.</summary>
public sealed class PostgreSqlAiLedger(NpgsqlDataSource source) : IAiLedger
{
    public const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS craft_ai_usage (
            scope text COLLATE "C" NOT NULL,
            subject text COLLATE "C" NOT NULL,
            day date NOT NULL,
            calls integer NOT NULL,
            characters bigint NOT NULL,
            tokens bigint NOT NULL DEFAULT 0,
            failures integer NOT NULL DEFAULT 0,
            PRIMARY KEY (scope, subject, day)
        );
        """;

    public async ValueTask ReserveAsync(AiAccount account, int characters, int dailyLimit, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dailyLimit);
        ArgumentOutOfRangeException.ThrowIfNegative(characters);
        await using NpgsqlCommand command = Command(account, """
            INSERT INTO craft_ai_usage(scope, subject, day, calls, characters)
            VALUES (@scope, @subject, @day, 1, @characters)
            ON CONFLICT (scope, subject, day) DO UPDATE
            SET calls = craft_ai_usage.calls + 1, characters = craft_ai_usage.characters + @characters
            WHERE craft_ai_usage.calls < @limit
            """);
        command.Parameters.AddWithValue("characters", characters);
        command.Parameters.AddWithValue("limit", dailyLimit);
        if (await command.ExecuteNonQueryAsync(token) == 0)
            throw new AiBudgetExceededException();
    }

    public async ValueTask CompleteAsync(AiAccount account, long reportedTokens, bool failed)
    {
        await using NpgsqlCommand command = Command(account, """
            UPDATE craft_ai_usage SET tokens = tokens + @tokens, failures = failures + @failures
            WHERE scope = @scope AND subject = @subject AND day = @day
            """);
        command.Parameters.AddWithValue("tokens", reportedTokens);
        command.Parameters.AddWithValue("failures", failed ? 1 : 0);
        if (await command.ExecuteNonQueryAsync() != 1)
            throw new InvalidOperationException("Missing AI reservation.");
    }

    public async Task<int> PruneAsync(DateOnly before, CancellationToken token)
    {
        if (before >= DateOnly.FromDateTime(DateTime.UtcNow))
            throw new ArgumentOutOfRangeException(nameof(before), "Keep current and previous UTC days.");

        await using NpgsqlCommand command = source.CreateCommand("DELETE FROM craft_ai_usage WHERE day < @before");
        command.Parameters.AddWithValue("before", before);
        return await command.ExecuteNonQueryAsync(token);
    }

    private NpgsqlCommand Command(AiAccount account, string sql)
    {
        NpgsqlCommand command = source.CreateCommand(sql);
        command.Parameters.AddWithValue("scope", account.Scope);
        command.Parameters.AddWithValue("subject", account.Subject);
        command.Parameters.AddWithValue("day", account.Day);
        return command;
    }
}
