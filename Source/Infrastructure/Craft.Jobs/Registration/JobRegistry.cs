using System.Collections.Frozen;
using System.Text.Json;
using Craft.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Craft.Jobs;

internal sealed record JobRequest(Guid EventId, string EventType, DateTime OccurredOnUtc, JsonElement Arguments) : IDomainEvent;

internal sealed record JobRegistration(string Name, string EventType, Type HandlerType, Type? ArgumentsType,
    Func<IServiceProvider, JsonElement, JobExecutionContext, CancellationToken, Task> Execute);

internal sealed class JobRegistry<TContext>(IEnumerable<JobRegistration> registrations, Type? tenantKeyType)
    where TContext : DbContext
{
    public const string Prefix = "craft.jobs:";

    private readonly FrozenDictionary<Type, JobRegistration> _byHandler = registrations.ToFrozenDictionary(job => job.HandlerType);
    private readonly FrozenDictionary<string, JobRegistration> _byEvent = registrations.ToFrozenDictionary(job => job.EventType, StringComparer.Ordinal);

    public Type? TenantKeyType { get; } = tenantKeyType;

    public IEnumerable<JobRegistration> Registrations => _byHandler.Values;

    public JobRegistration ResolveHandler(Type handlerType, Type? argumentsType)
    {
        if (!_byHandler.TryGetValue(handlerType, out JobRegistration? job) || job.ArgumentsType != argumentsType)
            throw new InvalidOperationException("The job handler and argument contract must be explicitly registered.");

        return job;
    }

    public JobRegistration ResolveEvent(string eventType)
        => _byEvent.TryGetValue(eventType, out JobRegistration? job)
            ? job : throw new InvalidOperationException("The job event name is not registered.");
}
