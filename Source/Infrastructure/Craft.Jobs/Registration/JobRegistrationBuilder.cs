using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Jobs;

public sealed class JobRegistrationBuilder<TContext> where TContext : DbContext
{
    private readonly List<JobRegistration> _jobs = [];

    public JobRegistrationBuilder<TContext> Add<TJob>(string name) where TJob : class, IBackgroundJob
        => Add(typeof(TJob), null, name, (provider, arguments, context, token) =>
        {
            if (arguments.ValueKind != JsonValueKind.Null)
                throw new InvalidOperationException("A parameterless job must contain null arguments.");

            return provider.GetRequiredService<TJob>().ExecuteAsync(context, token);
        });

    public JobRegistrationBuilder<TContext> Add<TJob, TArguments>(string name)
        where TJob : class, IBackgroundJob<TArguments>
        where TArguments : class
        => Add(typeof(TJob), typeof(TArguments), name, (provider, arguments, context, token) =>
        {
            TArguments value = arguments.Deserialize<TArguments>()
                ?? throw new InvalidOperationException("A parameterized job requires non-null arguments.");

            return provider.GetRequiredService<TJob>().ExecuteAsync(value, context, token);
        });

    internal JobRegistry<TContext> Build(Type? tenantKeyType)
    {
        if (_jobs.Count == 0)
            throw new InvalidOperationException("Register at least one job handler.");

        return new JobRegistry<TContext>(_jobs, tenantKeyType);
    }

    private JobRegistrationBuilder<TContext> Add(Type handler, Type? arguments, string name,
        Func<IServiceProvider, JsonElement, JobExecutionContext, CancellationToken, Task> execute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        string eventType = JobRegistry<TContext>.Prefix + name;
        if (eventType.Length > 128 || name.Any(character => !char.IsAsciiLetterOrDigit(character)
            && character is not ('.' or '-' or '_' or ':')))
            throw new ArgumentException("Use a bounded stable ASCII job name.", nameof(name));

        if (_jobs.Any(job => job.HandlerType == handler || job.EventType == eventType))
            throw new InvalidOperationException("Each handler and job name can be registered only once per context.");

        _jobs.Add(new JobRegistration(name, eventType, handler, arguments, execute));
        return this;
    }
}
