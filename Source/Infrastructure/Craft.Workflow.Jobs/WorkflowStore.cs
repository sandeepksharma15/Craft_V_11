using Craft.Jobs;
using Craft.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Craft.Workflow.Jobs;

/// <summary>Resolve the pinned definition and current eligible escalation recipient within the trusted workflow scope.</summary>
public interface IWorkflowDirectory
{
    WorkflowDefinition Resolve(string name, int version);
    Task<WorkflowActor> ResolveEscalationAsync(WorkflowInstance instance, CancellationToken token);
}

public sealed record WorkflowDeadline(Guid Id, int Revision);

public sealed class WorkflowStore<TContext>(TContext db, IWorkflowDirectory directory,
    IJobScheduler<TContext> scheduler, INotificationQueue<TContext, string> notifications) where TContext : DbContext
{
    public async Task<WorkflowInstance?> LoadAsync(string scope, Guid id, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        return await FindAsync(id, token, scope);
    }

    internal async Task<WorkflowInstance?> FindAsync(Guid id, CancellationToken token, string? scope = null)
    {
        IQueryable<WorkflowEntry> query = db.Set<WorkflowEntry>().AsNoTracking().Where(e => e.Id == id);
        if (scope is not null)
            query = query.Where(e => e.Scope == scope);

        WorkflowEntry[] rows = await query.OrderBy(e => e.Revision).ToArrayAsync(token);
        if (rows.Length == 0 || (scope is not null && rows.Any(row => row.Scope != scope)))
            return null;

        return WorkflowInstance.Restore(directory.Resolve(rows[0].Definition, rows[0].Version), rows);
    }

    private WorkflowEntry Persisted(WorkflowEntry entry)
    {
        if (db.Database.ProviderName != "Npgsql.EntityFrameworkCore.PostgreSQL")
            return entry;

        // PostgreSQL stores timestamps in whole microseconds relative to its epoch.
        static DateTimeOffset Normalize(DateTimeOffset value)
        {
            long ticks = value.UtcTicks - new DateTime(2000, 1, 1).Ticks;
            return value.AddTicks(-(ticks % TimeSpan.TicksPerMicrosecond));
        }

        return entry with { At = Normalize(entry.At), Due = entry.Due is { } due ? Normalize(due) : null };
    }

    /// <summary>Stage exactly one new revision. Commit once with domain changes, discarding the scope on failure.</summary>
    public async Task StageAsync(WorkflowInstance instance, CancellationToken token = default)
    {
        WorkflowEntry entry = instance.Current;
        if (entry.Revision > 1)
        {
            WorkflowInstance? saved = await LoadAsync(entry.Scope, entry.Id, token);
            if (saved is null || !saved.History.SequenceEqual(instance.History.Take(entry.Revision - 1).Select(Persisted)))
                throw new DbUpdateConcurrencyException("Reload the latest workflow before deciding.");
        }

        string recipient = entry.Assignee ?? instance.Requester;
        var notice = new NotificationRequest<string>(recipient, "workflow", "Workflow update",
            instance.Completed ? "Your request has a final decision." : "A request was assigned to you.");
        if (notifications.Queue(notice).IsFailure)
            throw new InvalidOperationException("Workflow notification could not be queued.");

        db.Set<WorkflowEntry>().Add(entry);
        if (entry.Due is DateTimeOffset due)
            scheduler.Schedule<WorkflowDeadlineJob<TContext>, WorkflowDeadline>(new(entry.Id, entry.Revision), due);
    }
}

public sealed class WorkflowDeadlineJob<TContext>(TContext db, WorkflowStore<TContext> store,
    IWorkflowDirectory directory, TimeProvider clock) : IBackgroundJob<WorkflowDeadline> where TContext : DbContext
{
    public async Task ExecuteAsync(WorkflowDeadline arguments, JobExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        WorkflowInstance? instance = await store.FindAsync(arguments.Id, cancellationToken);
        if (instance is null || instance.Current.Revision != arguments.Revision || instance.Current.Due is null)
            return;

        WorkflowActor target = await directory.ResolveEscalationAsync(instance, cancellationToken);
        await store.StageAsync(instance.Escalate(target, clock.GetUtcNow()), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

public static class WorkflowRegistration
{
    public static void ConfigureWorkflow(this ModelBuilder model)
    {
        model.Entity<WorkflowEntry>().HasKey(entry => new { entry.Id, entry.Revision });
    }

    public static JobRegistrationBuilder<TContext> AddWorkflowDeadlines<TContext>(this JobRegistrationBuilder<TContext> jobs)
        where TContext : DbContext
        => jobs.Add<WorkflowDeadlineJob<TContext>, WorkflowDeadline>("workflow.deadline.v1");
}
