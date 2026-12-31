using CraftModules;
using Craft.Blazor.Application;
using Craft.Blazor.CSS;
using Craft.Configuration;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Options;

namespace StarterUI.Hosting;

internal static class ApplicationServices
{
    public static void AddApplicationServices(this WebApplicationBuilder builder)
    {
        IServiceCollection services = builder.Services;
        services.AddCraftOptions<ApplicationOptions>(builder.Configuration, ApplicationOptions.Section);
        services.AddOptions<HttpsRedirectionOptions>()
            .Configure<IOptions<ApplicationOptions>>((redirect, settings) => redirect.HttpsPort = settings.Value.HttpsPort);

        services.AddCraftAspNetCore();
        services.AddHealthChecks();
        services.AddRazorComponents().AddInteractiveServerComponents();
        services.AddScoped<CraftNotificationService>();
        services.AddScoped<RequestBoard>();
        services.AddWorkspace<CraftWorkspace.DemoWorkspace>(app => app.AddModule<CraftWorkspace.WorkModule>());
    }
}
