using Craft.Outbox;

namespace Craft.Jobs;

public sealed record JobWorkerOptions
{
    public TimeSpan PollingInterval { get; init; } = TimeSpan.FromSeconds(5);
    public int MaximumTenantsPerPoll { get; init; } = 100;

    internal void Validate()
    {
        if (PollingInterval < TimeSpan.FromSeconds(1) || PollingInterval > TimeSpan.FromHours(1)
            || MaximumTenantsPerPoll is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(JobWorkerOptions), "Invalid job polling interval or tenant page limit.");
    }
}

public sealed record JobPollResult(int ProcessedPartitions, int SkippedPartitions, int FailedPartitions, OutboxDispatchResult Delivery);
