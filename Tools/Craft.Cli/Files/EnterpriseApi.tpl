namespace CraftModules.__Entity__;

internal sealed class __Entity__Endpoints : IRecordModule
{
    public void Register(IServiceCollection services)
    {
        services.AddScoped<I__Entity__Repository, __Entity__Repository>();
        services.AddScoped<__Entity__Service>();
    }

    public void Map(WebApplication app)
        => app.MapRecords<__Entity__Service, __Entity__Dto, __Entity__Draft>(__Entity__Definition.Key);
}
