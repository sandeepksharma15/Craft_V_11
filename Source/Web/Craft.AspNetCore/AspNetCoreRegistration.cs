using Craft.AspNetCore.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class AspNetCoreRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftAspNetCore()
        {
            ArgumentNullException.ThrowIfNull(services);

            services.AddProblemDetails();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IExceptionHandler, CraftExceptionHandler>());

            return services;
        }
    }
}
