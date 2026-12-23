using System.Text.Json;
using Craft.Data;
using Craft.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Jobs;

internal sealed class JobPublisher<TContext, TFallback>(TContext context, JobRegistry<TContext> registry, IJobScope<TContext> scope)
    : IOutboxPublisher
    where TContext : DbContext, ICraftDbContext
    where TFallback : class, IOutboxPublisher
{
    public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope handlerScope = await scope.CreateAsync(context, cancellationToken);
        IServiceProvider provider = handlerScope.ServiceProvider;

        if (!message.EventType.StartsWith(JobRegistry<TContext>.Prefix, StringComparison.Ordinal))
        {
            await provider.GetRequiredService<TFallback>().PublishAsync(message, cancellationToken);
            return;
        }

        JobRegistration job = registry.ResolveEvent(message.EventType);
        JobRequest request = JsonSerializer.Deserialize<JobRequest>(message.Payload)
            ?? throw new InvalidOperationException("The job payload is missing.");

        if (request.EventId != message.EventId || request.EventType != message.EventType)
            throw new InvalidOperationException("The job payload does not match the committed envelope.");

        JobExecutionContext execution = new(message.EventId, job.Name, message.OccurredOnUtc, message.Attempt);
        await job.Execute(provider, request.Arguments, execution, cancellationToken);
    }
}

internal sealed class RejectUnknownPublisher : IOutboxPublisher
{
    public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException("No destination was registered for non-job outbox events.");
}
