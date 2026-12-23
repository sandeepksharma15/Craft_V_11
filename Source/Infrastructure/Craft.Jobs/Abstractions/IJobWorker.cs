using Microsoft.EntityFrameworkCore;

namespace Craft.Jobs;

public interface IJobWorker<TContext> where TContext : DbContext
{
    /// <summary>Dispatch one bounded batch per authorized partition, in newly created worker scopes.</summary>
    Task<JobPollResult> RunOnceAsync(CancellationToken cancellationToken = default);
}

public interface IJobTenantSource
{
    /// <summary>Supply a bounded page of tenant identifiers authorized for system job processing.</summary>
    Task<IReadOnlyList<string>> GetTenantIdentifiersAsync(CancellationToken cancellationToken = default);
}
