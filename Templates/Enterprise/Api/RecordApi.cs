using System.Security.Claims;
using System.Globalization;
using System.Text.Json;
using Craft.Idempotency;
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

        builder.Services.AddScoped(services => new IdempotencyStore(
            services.GetRequiredService<RecordsDb>(), TimeProvider.System));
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
            try
            {
                if ((await db.Database.GetPendingMigrationsAsync(token)).Any())
                    return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

                await db.Records.AnyAsync(token);
                return Results.Ok();
            }
            catch (Exception error) when (error is System.Data.Common.DbException or TimeoutException)
            {
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        });
        foreach (IRecordModule module in Modules)
            module.Map(app);
    }

    private static Owner Current(HttpContext context)
        => new(context.User.FindFirstValue("scope")!, context.User.FindFirstValue("sub")!,
            context.Request.RouteValues["parentId"] is string id ? long.Parse(id) : null);

    public static void MapRecords<TService, TDto, TDraft>(this WebApplication app, string module, bool detail = false)
        where TService : ModuleService<TDto, TDraft>
        where TDto : class, IRecordReference
        where TDraft : class, ICreateDraft
    {
        int hours = app.Configuration.GetValue("Idempotency:RetentionHours", 24);
        if (hours is < 1 or > 8760)
            throw new InvalidOperationException("Configure retention between 1 and 8760 hours.");

        string scope = app.Configuration["Tenant"] is string tenant ? $"tenant:{tenant}" : "application";
        RouteGroupBuilder group = app.MapGroup("/api/modules/" + module + (detail ? "/{parentId:long:min(1)}/details" : ""))
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireClaim("scope", scope)
                .RequireAssertion(context => context.User.FindFirstValue("sub") is { Length: > 0 and <= 128 }));

        group.MapGet("", async ([AsParameters] RecordQuery query, HttpContext context,
            TService service, CancellationToken token) =>
        {
            if (query.Page is < 1 or > 1000000 || query.Size is < 1 or > 100 ||
                query.Search?.Length > 200 || query.Name?.Length > 200 || query.Category?.Length > 200 ||
                !service.Supports(query))
                return Results.Problem(statusCode: 400, title: "Invalid page, filter or sort.");

            return Results.Ok(await service.ListAsync(Current(context), query, token));
        }).RequireAuthorization(policy => policy.RequireClaim("permission", module + ".read"));

        async Task<IResult> Save(HttpContext context, TService service, long id, long revision,
            TDraft? draft, CancellationToken token)
        {
            (Outcome status, TDto? item) = await service.SaveAsync(Current(context), id, revision, draft, token);
            return Result(status, item, draft);
        }

        static IResult Result(Outcome status, TDto? item, TDraft? draft)
        {
            return status switch
            {
                Outcome.Invalid when draft is not null && ModuleService<TDto, TDraft>.Validate(draft) is { Count: > 0 } errors
                    => Results.ValidationProblem(errors),
                Outcome.Invalid => Results.Problem(statusCode: 400, title: "Check record fields and revision."),
                Outcome.Conflict => Results.Problem(statusCode: 409, title: "Refresh the revision and check for dependent records."),
                Outcome.Missing => Results.Problem(statusCode: 404, title: "Record unavailable."),
                _ => draft is null ? Results.NoContent() : Results.Ok(item)
            };
        }

        RouteGroupBuilder writes = group.MapGroup("")
            .RequireAuthorization(policy => policy.RequireClaim("permission", module + ".write"));
        writes.MapPost("", async (HttpContext context, TService service, IdempotencyStore store,
            TDraft draft, CancellationToken token) =>
        {
            if (!context.Request.Headers.TryGetValue("Idempotency-Key", out var keys) || keys.Count != 1
                || !Guid.TryParseExact(keys[0], "D", out Guid key) || key == Guid.Empty)
                return Results.Problem(statusCode: 400, title: "Supply a nonempty Idempotency-Key UUID.");

            Owner owner = Current(context);
            string operation = owner.ParentId is long parent
                ? FormattableString.Invariant($"{module}.details:{parent}") : module + ".create";
            var identity = new OperationKey(owner.Scope, owner.Account, operation, key);
            // Draft metadata is persisted in the browser. Only the header identifies the operation.
            draft.RequestKey = Guid.Empty;
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(draft);
            Outcome status = Outcome.Invalid;
            TDto? item = null;
            ReceiptResult receipt = await store.ExecuteAsync(identity, payload, TimeSpan.FromHours(hours), async ct =>
            {
                (status, item) = await service.SaveAsync(owner, 0, 0, draft, ct);
                return status == Outcome.Saved ? item!.Id.ToString(CultureInfo.InvariantCulture) : null;
            }, token);

            if (receipt.Status == ReceiptStatus.Conflict)
            {
                context.Response.Headers["Idempotency-Conflict"] = "true";
                return Results.Problem(statusCode: 409, title: "This key belongs to a different request.");
            }

            if (receipt.Status == ReceiptStatus.Replayed)
            {
                context.Response.Headers["Idempotency-Replayed"] = "true";
                long id = long.Parse(receipt.Reference!, CultureInfo.InvariantCulture);
                TDto? current = await service.FindAsync(owner, id, token);
                return current is null ? Results.Problem(statusCode: 410, title: "Created record unavailable.")
                    : Results.Ok(current);
            }

            return Result(status, item, draft);
        });
        writes.MapPut("/{id:long:min(1)}", (HttpContext context, TService service, long id, long revision,
            TDraft draft, CancellationToken token) => Save(context, service, id, revision, draft, token));
        writes.MapDelete("/{id:long:min(1)}", (HttpContext context, TService service, long id, long revision,
            CancellationToken token) => Save(context, service, id, revision, null, token));
    }
}
