using Craft.AspNetCore.Logging;

namespace Microsoft.Extensions.DependencyInjection;

public static class RequestLoggingRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftRequestLogging(Action<RequestLoggingOptions>? configure = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            services.AddOptions<RequestLoggingOptions>();

            if (configure is not null)
                services.Configure(configure);

            return services;
        }
    }
}
