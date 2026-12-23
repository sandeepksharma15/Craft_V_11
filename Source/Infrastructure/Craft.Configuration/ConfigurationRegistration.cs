using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Craft.Configuration;

public static class ConfigurationRegistration
{
    /// <summary>Bind a required section to native options, reject unknown keys and validate at host startup and on reload.</summary>
    public static OptionsBuilder<TOptions> AddCraftOptions<TOptions>(this IServiceCollection services,
        IConfiguration configuration, string sectionPath, string? name = null, Action<BinderOptions>? configureBinder = null)
        where TOptions : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(sectionPath);

        IConfigurationSection section = configuration.GetRequiredSection(sectionPath);

        return services.AddOptions<TOptions>(name)
            .Bind(section, binder =>
            {
                binder.ErrorOnUnknownConfiguration = true;
                configureBinder?.Invoke(binder);
            })
            .Validate(_ => section.Exists(), $"Required configuration section '{section.Path}' is missing.")
            .ValidateDataAnnotations()
            .ValidateOnStart();
    }
}
