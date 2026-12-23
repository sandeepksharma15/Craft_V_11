using Microsoft.EntityFrameworkCore;

namespace Craft.Jobs;

public interface IJobScheduler<TContext> where TContext : DbContext
{
    /// <summary>Stage an immediate or delayed job in the current context. The caller commits the unit of work.</summary>
    Guid Schedule<TJob>(DateTimeOffset? notBefore = null, Guid? jobId = null)
        where TJob : class, IBackgroundJob;

    /// <summary>Stage a typed argument snapshot in the current context without saving or executing it.</summary>
    Guid Schedule<TJob, TArguments>(TArguments arguments, DateTimeOffset? notBefore = null, Guid? jobId = null)
        where TJob : class, IBackgroundJob<TArguments>
        where TArguments : class;
}
