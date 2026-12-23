namespace Craft.Outbox;

public sealed record OutboxOptions
{
    public int BatchSize { get; init; } = 50;
    public int MaximumAttempts { get; init; } = 5;
    public TimeSpan LeaseDuration { get; init; } = TimeSpan.FromMinutes(2);
    public TimeSpan InitialRetryDelay { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan MaximumRetryDelay { get; init; } = TimeSpan.FromMinutes(15);

    internal void Validate()
    {
        if (BatchSize is < 1 or > 500 || MaximumAttempts is < 1 or > 100
            || LeaseDuration < TimeSpan.FromSeconds(1) || LeaseDuration > TimeSpan.FromHours(1)
            || InitialRetryDelay < TimeSpan.FromSeconds(1) || MaximumRetryDelay < InitialRetryDelay
            || MaximumRetryDelay > TimeSpan.FromDays(1))
            throw new ArgumentOutOfRangeException(nameof(OutboxOptions), "Invalid outbox batch, attempt, lease or retry limits.");
    }

    internal TimeSpan RetryDelay(int attempt)
        => TimeSpan.FromSeconds(Math.Min(MaximumRetryDelay.TotalSeconds, InitialRetryDelay.TotalSeconds * Math.Pow(2, attempt - 1)));
}
