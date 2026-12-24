using Craft.AspNetCore.Errors;
using Mapster;
using MapsterMapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Craft.Controllers;

public static class ControllerRegistration
{
    /// <summary>Register controllers and a host-local mapper with explicitly configured DTO mappings.</summary>
    public static IMvcBuilder AddCraftControllers(this IServiceCollection services, Action<TypeAdapterConfig> configureMapping)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureMapping);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(TypeAdapterConfig)
            || descriptor.ServiceType == typeof(IMapper)))
            throw new InvalidOperationException("Mapping is already registered. Use AddCraftControllers() with the existing mapper.");

        TypeAdapterConfig mapping = new();
        configureMapping(mapping);
        services.AddSingleton(mapping);
        services.AddScoped<IMapper, Mapper>();

        return services.AddCraftControllers();
    }

    public static IMvcBuilder AddCraftControllers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddCraftAspNetCore();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ICraftExceptionMapper, ControllerExceptionMapper>());

        return services.AddControllers();
    }
}
