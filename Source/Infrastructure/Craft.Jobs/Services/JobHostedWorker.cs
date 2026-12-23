using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Craft.Jobs;

internal sealed record JobWorkerConfiguration<TContext>(JobWorkerOptions Options) where TContext : DbContext;

internal sealed class JobHostedWorker<TContext>(IJobWorker<TContext> worker, JobWorkerConfiguration<TContext> configuration,
    TimeProvider clock, ILogger<JobHostedWorker<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                JobPollResult result = await worker.RunOnceAsync(stoppingToken);

                if (result.SkippedPartitions != 0 || result.FailedPartitions != 0)
                    logger.LogWarning("Job poll processed {Processed}, skipped {Skipped}, failed {Failed} partitions.",
                        result.ProcessedPartitions, result.SkippedPartitions, result.FailedPartitions);
            }
            catch (Exception exception)
            {
                if (stoppingToken.IsCancellationRequested)
                    break;

                logger.LogWarning("Job poll failed ({ExceptionType}).", exception.GetType().Name);
            }

            await Task.Delay(configuration.Options.PollingInterval, clock, stoppingToken);
        }
    }
}
