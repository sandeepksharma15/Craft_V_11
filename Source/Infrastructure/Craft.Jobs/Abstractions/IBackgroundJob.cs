namespace Craft.Jobs;

public interface IBackgroundJob
{
    Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken = default);
}

public interface IBackgroundJob<in TArguments> where TArguments : class
{
    Task ExecuteAsync(TArguments arguments, JobExecutionContext context, CancellationToken cancellationToken = default);
}
