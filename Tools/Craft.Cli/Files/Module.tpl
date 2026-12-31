namespace CraftModules.__Entity__;

public sealed class __Entity__Module() : StarterModule("__Key__", "__Entity__")
{
    public override void Register(Craft.Blazor.Application.ApplicationBuilder builder)
        => builder.AddPage<__Entity__Page>("__Key__", "Records", Title, "__Keywords__", Read);

    public override void Configure(IServiceCollection services) => services.AddScoped<__Entity__Service>();__Map__
}
