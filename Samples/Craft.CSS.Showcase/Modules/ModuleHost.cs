using Craft.Blazor.Application;

namespace CraftModules;

public abstract class StarterModule(string key, string title) : IApplicationModule
{
    public string Title { get; } = title;
    public string Read { get; } = $"{key}.read";
    public string Write { get; } = $"{key}.write";

    public abstract void Register(Craft.Blazor.Application.ApplicationBuilder builder);
    public abstract void Configure(IServiceCollection services);

    public virtual void Map(WebApplication app) { }
}

public static class ModuleHost
{
    public static IReadOnlyList<StarterModule> Items { get; } = typeof(ModuleHost).Assembly.GetTypes()
        .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(StarterModule)))
        .OrderBy(type => type.FullName, StringComparer.Ordinal)
        .Select(type => (StarterModule)Activator.CreateInstance(type)!).ToArray();

    public static void AddWorkspace<TStore>(this IServiceCollection services,
        Action<Craft.Blazor.Application.ApplicationBuilder> configure) where TStore : class, IWorkspaceStore
    {
        foreach (StarterModule module in Items)
            module.Configure(services);

        services.AddCraftApplication<TStore>(builder =>
        {
            configure(builder);
            foreach (StarterModule module in Items)
                module.Register(builder);
        });
    }

    public static void MapModules(this WebApplication app)
    {
        foreach (StarterModule module in Items)
            module.Map(app);
    }
}
