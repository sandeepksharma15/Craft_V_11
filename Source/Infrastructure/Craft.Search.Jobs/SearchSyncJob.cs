using Craft.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Craft.Search.Jobs;

public interface ISearchSource
{
    /// <summary>Resolve current content or a versioned deletion from the authoritative store.</summary>
    Task<SearchChange> LoadAsync(SearchKey key, CancellationToken token);
}

public sealed class SearchSyncJob(ISearchSource source, ISearchIndex index) : IBackgroundJob<SearchKey>
{
    public async Task ExecuteAsync(SearchKey arguments, JobExecutionContext context, CancellationToken cancellationToken = default)
    {
        arguments.Validate();
        SearchChange change = await source.LoadAsync(arguments, cancellationToken);
        if (change.Key != arguments)
            throw new InvalidOperationException("Search source returned a different key.");

        await index.ApplyAsync(change, cancellationToken);
    }
}

public static class SearchScheduling
{
    public static JobRegistrationBuilder<TContext> AddSearchSync<TContext>(this JobRegistrationBuilder<TContext> jobs)
        where TContext : DbContext
        => jobs.Add<SearchSyncJob, SearchKey>("search.sync.v1");

    public static Guid ScheduleSearchSync<TContext>(this IJobScheduler<TContext> scheduler, SearchKey key)
        where TContext : DbContext
    {
        key.Validate();
        return scheduler.Schedule<SearchSyncJob, SearchKey>(key);
    }
}
