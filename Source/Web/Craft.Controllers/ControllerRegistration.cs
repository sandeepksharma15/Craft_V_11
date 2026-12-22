using Craft.AspNetCore.Errors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Craft.Controllers;

public static class ControllerRegistration
{
    public static IMvcBuilder AddCraftControllers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCraftAspNetCore();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ICraftExceptionMapper, ControllerExceptionMapper>());

        return services.AddControllers();
    }
}
