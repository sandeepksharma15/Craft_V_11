using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Events;

namespace Microsoft.Extensions.DependencyInjection;

public static class LoggingRegistration
{
    extension(IServiceCollection services)
    {
        /// <summary>Use host-owned Serilog with native configuration and structured ILogger scopes. Select sinks explicitly.</summary>
        public IServiceCollection AddCraftSerilog(IConfiguration configuration, Action<LoggerConfiguration>? configure = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            if (services.Any(descriptor => descriptor.ServiceType == typeof(Serilog.ILogger)
                || descriptor.ServiceType == typeof(IDiagnosticContext)))
                throw new InvalidOperationException("Register Serilog only once in a host.");

            if (configure is null && !configuration.GetSection("Serilog").Exists())
                throw new InvalidOperationException("Configure a Serilog section or supply a logger configuration action with a sink.");

            return services.AddSerilog((_, logger) =>
            {
                logger.MinimumLevel.Information()
                    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                    .MinimumLevel.Override("System", LogEventLevel.Warning)
                    .Enrich.FromLogContext()
                    .ReadFrom.Configuration(configuration);

                configure?.Invoke(logger);
            }, preserveStaticLogger: true, writeToProviders: false);
        }
    }
}
