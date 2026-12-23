using System.Text.Json;
using Craft.Data;
using Craft.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Craft.Jobs;

internal sealed class JobScheduler<TContext>(TContext context, JobRegistry<TContext> registry,
    IJobScope<TContext> scope, TimeProvider clock) : IJobScheduler<TContext>
    where TContext : DbContext, ICraftDbContext
{
    public Guid Schedule<TJob>(DateTimeOffset? notBefore = null, Guid? jobId = null)
        where TJob : class, IBackgroundJob
        => Stage(registry.ResolveHandler(typeof(TJob), null), JsonSerializer.SerializeToElement<object?>(null), notBefore, jobId);

    public Guid Schedule<TJob, TArguments>(TArguments arguments, DateTimeOffset? notBefore = null, Guid? jobId = null)
        where TJob : class, IBackgroundJob<TArguments>
        where TArguments : class
    {
        ArgumentNullException.ThrowIfNull(arguments);
        JobRegistration job = registry.ResolveHandler(typeof(TJob), typeof(TArguments));

        return Stage(job, JsonSerializer.SerializeToElement(arguments, typeof(TArguments)), notBefore, jobId);
    }

    private Guid Stage(JobRegistration job, JsonElement arguments, DateTimeOffset? notBefore, Guid? jobId)
    {
        scope.Validate(context);

        DateTimeOffset now = clock.GetUtcNow();
        Guid id = jobId ?? Guid.NewGuid();
        JobRequest request = new(id, job.EventType, now.UtcDateTime, arguments);
        context.EnqueueOutbox(request, notBefore ?? now);

        return id;
    }
}
