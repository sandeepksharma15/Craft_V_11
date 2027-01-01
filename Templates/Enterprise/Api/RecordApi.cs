using System.Security.Claims;
using Application;
using Contracts;
using Infrastructure;
using Microsoft.EntityFrameworkCore;

internal interface IRecordModule
{
    void Register(IServiceCollection services);
    void Map(WebApplication app);
}

internal static class RecordApi
{
    private static readonly IRecordModule[] Modules = typeof(RecordApi).Assembly.GetTypes()
        .Where(type => !type.IsAbstract && typeof(IRecordModule).IsAssignableFrom(type))
        .Select(type => (IRecordModule)Activator.CreateInstance(type)!).ToArray();

    public static void Register(WebApplicationBuilder builder)
    {
        string? connection = builder.Configuration.GetConnectionString("Records");
        string? provider = builder.Configuration["Records:Provider"];
        if (builder.Environment.IsDevelopment() && provider is null && connection is null)
        {
            Directory.CreateDirectory("App_Data");
            provider = "Sqlite";
            connection = "Data Source=App_Data/records.db";
        }

        if (string.IsNullOrWhiteSpace(connection) || string.IsNullOrWhiteSpace(provider))
            throw new InvalidOperationException("Configure Records:Provider and ConnectionStrings:Records.");

        builder.Services.AddDbContext<RecordsDb>(options => RecordsDb.Configure(options, provider, connection));
        foreach (IRecordModule module in Modules)
            module.Register(builder.Services);
    }

    public static async Task MigrateAsync(IServiceProvider services)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RecordsDb>().Database.MigrateAsync();
    }

    public static void Map(WebApplication app)
    {
        app.MapGet("/health/ready", async (RecordsDb db, CancellationToken token) =>
        {
            await db.Records.AnyAsync(token);
            return Results.Ok();
        });
        foreach (IRecordModule module in Modules)
            module.Map(app);
    }

    private static Owner Current(ClaimsPrincipal user)
        => new(user.FindFirstValue("scope")!, user.FindFirstValue("sub")!);

    public static void MapRecords<TService, TDto, TDraft>(this WebApplication app, string module)
        where TService : RecordService<TDto, TDraft> where TDraft : class, IRecordDraft
    {
        string scope = app.Configuration["Tenant"] is string tenant ? $"tenant:{tenant}" : "application";
        RouteGroupBuilder group = app.MapGroup("/api/modules/" + module)
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireClaim("scope", scope)
                .RequireAssertion(context => context.User.FindFirstValue("sub") is { Length: > 0 and <= 128 }));

        group.MapGet("", async ([AsParameters] RecordQuery query, ClaimsPrincipal user,
            TService service, CancellationToken token) =>
        {
            if (query.Page is < 1 or > 1000000 || query.Size is < 1 or > 100 ||
                query.Search?.Length > 200 || query.Name?.Length > 200 || query.Category?.Length > 200 ||
                query.Sort is not (null or "Name" or "Category" or "Active"))
                return Results.Problem(statusCode: 400, title: "Invalid page, filter or sort.");

            return Results.Ok(await service.ListAsync(Current(user), query, token));
        }).RequireAuthorization(policy => policy.RequireClaim("permission", module + ".read"));

        async Task<IResult> Save(ClaimsPrincipal user, TService service, long id, long revision,
            TDraft? draft, CancellationToken token)
        {
            (Outcome status, TDto? item) = await service.SaveAsync(Current(user), id, revision, draft, token);
            return status switch
            {
                Outcome.Invalid when draft is not null && RecordService<TDto, TDraft>.Validate(draft) is { Count: > 0 } errors
                    => Results.ValidationProblem(errors),
                Outcome.Invalid => Results.Problem(statusCode: 400, title: "Check record fields and revision."),
                Outcome.Conflict => Results.Problem(statusCode: 409, title: "Refresh the stale revision."),
                Outcome.Missing => Results.Problem(statusCode: 404, title: "Record unavailable."),
                _ => draft is null ? Results.NoContent() : Results.Ok(item)
            };
        }

        RouteGroupBuilder writes = group.MapGroup("")
            .RequireAuthorization(policy => policy.RequireClaim("permission", module + ".write"));
        writes.MapPost("", (ClaimsPrincipal user, TService service, TDraft draft, CancellationToken token)
            => Save(user, service, 0, 0, draft, token));
        writes.MapPut("/{id:long:min(1)}", (ClaimsPrincipal user, TService service, long id, long revision,
            TDraft draft, CancellationToken token) => Save(user, service, id, revision, draft, token));
        writes.MapDelete("/{id:long:min(1)}", (ClaimsPrincipal user, TService service, long id, long revision,
            CancellationToken token) => Save(user, service, id, revision, null, token));
    }
}
