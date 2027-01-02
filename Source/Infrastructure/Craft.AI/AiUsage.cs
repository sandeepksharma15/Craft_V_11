namespace Craft.AI;

public sealed record AiActor(string Scope, string Subject, Func<string, bool> Can);

public sealed record AiLimits(int DailyCalls = 100, int MaxInputCharacters = 24000, int MaxOutputTokens = 1024);

public sealed record AiUsage(int Calls, long InputCharacters, long ReportedTokens, int Failures);

public sealed record AiAccount(string Scope, string Subject, DateOnly Day);

/// <summary>Reserve one provider request atomically. Implement a shared ledger for multiple workers.</summary>
public interface IAiLedger
{
    ValueTask ReserveAsync(AiAccount account, int characters, int dailyLimit, CancellationToken token);
    ValueTask CompleteAsync(AiAccount account, long reportedTokens, bool failed);
}

public sealed class AiContextTooLargeException(int required, int limit)
    : ArgumentOutOfRangeException("sources", "Select a shorter excerpt or ask about fewer sources.")
{
    public int RequiredCharacters { get; } = required;
    public int MaximumCharacters { get; } = limit;
}

public sealed class AiBudgetExceededException() : InvalidOperationException("Daily AI request budget exhausted.");

public sealed class MemoryAiLedger : IAiLedger
{
    private readonly Lock _gate = new();
    private readonly Dictionary<AiAccount, AiUsage> _usage = [];

    public AiUsage Read(AiAccount account)
    {
        lock (_gate)
            return _usage.GetValueOrDefault(account) ?? new AiUsage(0, 0, 0, 0);
    }

    public ValueTask ReserveAsync(AiAccount account, int characters, int dailyLimit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (_gate)
        {
            AiUsage current = Read(account);
            if (current.Calls >= dailyLimit)
                throw new AiBudgetExceededException();

            _usage[account] = current with
            {
                Calls = current.Calls + 1,
                InputCharacters = current.InputCharacters + characters
            };
        }
        return ValueTask.CompletedTask;
    }

    public ValueTask CompleteAsync(AiAccount account, long reportedTokens, bool failed)
    {
        lock (_gate)
        {
            AiUsage current = _usage[account];
            _usage[account] = current with
            {
                ReportedTokens = current.ReportedTokens + reportedTokens,
                Failures = current.Failures + (failed ? 1 : 0)
            };
        }
        return ValueTask.CompletedTask;
    }
}
