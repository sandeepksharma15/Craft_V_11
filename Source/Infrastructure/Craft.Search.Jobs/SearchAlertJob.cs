using Craft.Jobs;
using Craft.Search.Advanced;
using Microsoft.EntityFrameworkCore;

namespace Craft.Search.Jobs;

public sealed record SearchAlertDelivery(SearchOwner Owner, Guid SearchId, int Version);

public sealed record SearchAlertRequest(SearchOwner Owner, Guid SearchId)
{
    public SearchAlertDelivery Delivery(int version) => new(Owner, SearchId, version);
}

public interface ISearchAlertHost
{
    /// <summary>Return null when the owner is inactive. Rebuild grants and record access on every attempt.</summary>
    Task<SearchAccess?> ResolveAsync(SearchOwner owner, CancellationToken token);

    /// <summary>Accept a generic notification once per owner, search and version. Reauthorize when opened.</summary>
    Task NotifyAsync(SearchAlertRequest request, int version, CancellationToken token);
}

public sealed class SearchAlertJob(ISavedSearchStore store, ISearchAlertHost host, AdvancedSearch engine)
    : IBackgroundJob<SearchAlertRequest>
{
    public async Task ExecuteAsync(SearchAlertRequest arguments, JobExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        arguments.Owner.Validate();
        SearchAccess? access = await host.ResolveAsync(arguments.Owner, cancellationToken);
        if (access is null)
            return;
        if (access.Scope != arguments.Owner.Scope)
            throw new UnauthorizedAccessException();

        await new SavedSearches(store).CheckAsync(arguments.Owner, arguments.SearchId,
            async (plan, token) => (await engine.RunAsync(access, plan, token)).Hits, cancellationToken,
            (version, token) => host.NotifyAsync(arguments, version, token));
    }
}

public static class SearchAlertScheduling
{
    public static JobRegistrationBuilder<TContext> AddSearchAlerts<TContext>(this JobRegistrationBuilder<TContext> jobs)
        where TContext : DbContext
        => jobs.Add<SearchAlertJob, SearchAlertRequest>("search.alert.v1");

    public static Guid ScheduleSearchAlert<TContext>(this IJobScheduler<TContext> scheduler,
        SearchOwner owner, Guid searchId, DateTimeOffset notBefore) where TContext : DbContext
    {
        owner.Validate();
        if (searchId == Guid.Empty)
            throw new ArgumentException("A saved search ID is required.", nameof(searchId));

        return scheduler.Schedule<SearchAlertJob, SearchAlertRequest>(new(owner, searchId), notBefore);
    }
}
