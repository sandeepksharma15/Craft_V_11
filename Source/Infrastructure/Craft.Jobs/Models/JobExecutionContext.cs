namespace Craft.Jobs;

/// <summary>Immutable metadata for a delivery attempt. JobId is stable across retries.</summary>
public sealed record JobExecutionContext(Guid JobId, string JobName, DateTime CreatedOnUtc, int Attempt);
