# Craft.HttpServices

.NET 11 interface-based HTTP clients for Craft.Controllers. Consumers depend on read, CRUD, soft-delete or combined query interfaces; overridable classes provide the implementations. `HttpServiceBase` is the smaller base for custom endpoints. The client has no ASP.NET Core, EF Core or repository dependency.

## Setup

Use `HttpClientFactory` and an application-owned Mapster configuration. The same injected `MapsterMapper.IMapper` pattern applies to controllers and custom repositories; entity repositories do not require a mapper.

```csharp
TypeAdapterConfig mapping = new();
mapping.NewConfig<CustomerEditor, CreateCustomer>();
services.AddSingleton(mapping);
services.AddScoped<IMapper, Mapper>();
services.AddHttpClient<ICustomersService, CustomersService>(client =>
{
    client.BaseAddress = new Uri(configuration["ApiBaseUrl"]!);
    client.Timeout = Timeout.InfiniteTimeSpan; // HttpServiceOptions owns the send/body deadline.
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
});

public interface ICustomersService
    : IHttpSoftDeleteService<CustomerDto, CreateCustomer, UpdateCustomer, Guid>
{
    Task<HttpResult<CustomerDto>> CreateFromEditorAsync(CustomerEditor editor,
        CancellationToken cancellationToken = default);
}

public sealed class CustomersService(HttpClient client, IMapper mapper)
    : HttpSoftDeleteService<CustomerDto, CreateCustomer, UpdateCustomer, Guid>(
        client, "api/customers", mapper), ICustomersService
{
    public Task<HttpResult<CustomerDto>> CreateFromEditorAsync(CustomerEditor editor,
        CancellationToken cancellationToken = default)
        => CreateAsync(Mapper.Map<CustomerEditor, CreateCustomer>(editor), cancellationToken);
}
```

Inject `ICustomersService` into consumers. Typed clients are transient; do not capture them in singletons. Keep application mapping configuration immutable after registration. Server-side delegated handlers have their own factory scope: do not assume it is the current Blazor circuit or HTTP request scope. Cookie-based browser hosts need their own credential and antiforgery setup rather than this bearer/service-client handler example.

| Contract | Capabilities |
|---|---|
| `IHttpReadService<TResponse,TKey>` | Item/page reads, count, any, exists |
| `IHttpCrudService<TResponse,TCreate,TUpdate,TKey>` | Reads plus single/batch create, update, delete |
| `IHttpSoftDeleteService<TResponse,TCreate,TUpdate,TKey>` | CRUD plus deleted-item reads and restoration |
| `IHttpQueryService<TResponse>` | Query-only search, count and any |
| `IHttpQueryReadService<TResponse,TKey>` | Reads plus queries |
| `IHttpQueryService<TResponse,TCreate,TUpdate,TKey>` | CRUD plus queries |
| `IHttpQuerySoftDeleteService<TResponse,TCreate,TUpdate,TKey>` | Soft-delete CRUD plus queries |

All combined contracts and implementations also have default-key variants with the final key argument omitted. The one-argument `IHttpQueryService<TResponse>` remains a query-only capability. No reflection-based service scanning or additional registration wrapper is required: standard `AddHttpClient<TInterface,TImplementation>` handles substitution, handler composition and lifetime management.

Code is organized into `Abstractions`, `Services`, `Models` and `Options`; the public namespace remains `Craft.HttpServices`.

The base address must end with `/`; endpoint paths are relative without leading/trailing slashes. Omit the last generic key argument to use the solution's `KeyType`. DTOs need no domain interfaces. Override `FormatKey` for custom keys; keys must fit one route segment (no slash, backslash or dot-only key).

## Results and concurrency

```csharp
HttpResult<CustomerDto> loaded = await customers.GetAsync(id, cancellationToken: token);
if (loaded.Outcome.IsSuccess)
{
    HttpResult<CustomerDto> saved = await customers.UpdateAsync(
        id, changes, loaded.Response.ETag, token);
    // Handle saved.Outcome; retain the new ETag after success.
}
```

`Outcome` is Craft.Core's `Result<T>` (or `Result` for no-content operations). `Response` preserves status, ETag, Location and optional problem details, validation fields and unknown JSON extensions. `Map` transforms a successful payload while preserving metadata and errors. There is no server-side result envelope.

HTTP errors, network failures, timeouts and invalid/oversized JSON responses become failed outcomes. Failures before response headers have no HTTP status; failures while reading a body retain the received status. Malformed or oversized error bodies retain the HTTP error classification with no parsed problem. Errors use stable `http.*` codes; remote application-specific data remains in `Response.Problem`. Caller cancellation propagates; configuration and programming errors are not hidden. Remote problem text is untrusted text, never HTML; Location is metadata and is not followed automatically.

Pass the original ETag to update/delete/restore. Missing tokens reach the server's 428 response; weak, wildcard and malformed tokens are rejected locally. There are no automatic write retries or token refreshes. A lost response can mean a write committed: reconcile before retrying. For restoration, use the deletion response ETag or explicitly fetch the deleted entity. Batch update/delete/restore use per-item `EntityUpdate<TKey,TUpdate>` / `EntityReference<TKey>` tokens; response DTOs must expose per-item ETags for batch editing. Empty batches, null items/models/IDs, duplicate IDs and invalid supplied batch tokens are rejected before sending. Missing tokens still reach the server, which knows whether the resource requires concurrency checks.

Read methods include `GetAsync`, `GetPageAsync`, `CountAsync`, `AnyAsync` and `ExistsAsync`. CRUD adds single and batch create/update/delete; soft-delete adds `GetDeletedAsync`, `RestoreAsync` and `RestoreBatchAsync`. Page size omission uses the server default. Server limits and authorization remain authoritative. No unbounded get-all or permanent-delete endpoint is exposed.

## Custom endpoints and configuration

```csharp
public sealed class HealthService(HttpClient client) : HttpServiceBase(client)
{
    public Task<HttpResult<HealthDto>> GetAsync(CancellationToken cancellationToken = default)
        => SendAsync<HealthDto>(HttpMethod.Get, "api/health", cancellationToken: cancellationToken);
}
```

Protected `SendAsync<T>` reads a non-null JSON value; non-generic `SendAsync` expects no payload. Both accept method, relative path, optional body, ETag and cancellation. Pass `HttpServiceOptions` to a base constructor to customize JSON, the send/body timeout (30 seconds by default) and the buffered response limit (4 MiB by default). Options are snapshotted. Use host `IOptions<HttpServiceOptions>` when external configuration is needed. Large downloads/streaming belong in a dedicated service.

Hosts configure credentials, trusted origins, cookies/antiforgery, redirect policy and any safe-read resilience through HttpClient handlers. Cross-origin browser clients must expose `ETag` and `Location` via CORS and allow `If-Match`. Authentication handlers must be chosen for the actual host authentication flow; generic clients neither obtain tokens nor navigate to login. This library does not own or dispose injected HttpClient instances; each operation disposes its request, response and streams.


## Browser host setup

For a cross-origin browser host, configure an explicit origin and expose concurrency metadata on the server:

```csharp
services.AddCors(options => options.AddPolicy("CraftBrowser", policy => policy
    .WithOrigins(configuration["UiOrigin"]!)
    .WithMethods("GET", "POST", "PUT", "DELETE")
    .WithHeaders("Content-Type", "Authorization", "If-Match", "X-CSRF-TOKEN")
    .WithExposedHeaders("ETag", "Location")));
// After routing, before authentication/authorization and mapped endpoints:
app.UseCors("CraftBrowser");
```

Cookie authentication additionally needs `AllowCredentials`, browser credentials enabled, a server-generated antiforgery token and server-side validation for unsafe requests. `X-CSRF-TOKEN` must match the server's configured header name. CORS alone is not CSRF protection. Bearer tokens must come from the host's trusted authentication provider and be attached only to the intended API origin; disable redirects or enforce a trusted redirect policy. Do not store tokens in a singleton handler or retry writes after a 401 automatically. Use the host's Serilog provider for standard HttpClientFactory diagnostics and redact sensitive headers/URLs in host logging configuration.

## Endpoint-dependent features

These are specific contract blockers, rather than a claim that more client features are always better:

- **Conditional-read caching:** current controllers explicitly send `Cache-Control: no-store`. Their ETags protect writes and do not version expanded representations. Conditional GET/304 support and per-user/tenant cache rules must be defined on the server first.
- **Automatic write retries:** the server has no idempotency-key persistence/replay contract. A timed-out write may already have committed. Automatically replaying it can duplicate changes; reconciliation is required. Safe-read retry policy may be configured by a host handler with a bounded budget.
- **File streaming:** there are no upload/download routes in the existing controllers. Content type, size limits, partial-transfer behavior, ownership and authorization need an actual endpoint contract. This JSON client deliberately bounds buffering.
- **Application error codes:** `http.<status>`, `http.timeout`, `http.unavailable` and `http.invalid_response` are stable client codes. Application codes are preserved in `Response.Problem.Extensions`; mapping them into Core errors needs an agreed server ProblemDetails schema.
- **Native AOT:** callers can supply generated metadata through `HttpServiceOptions.JsonOptions.TypeInfoResolver`. Include every request/response shape, collection, `Page<T>`, scalar and `HttpProblem`; no reflection fallback is added by the client. Native AOT support cannot be claimed until the consuming application's DTO metadata and Mapster configuration are published and tested under trimming/AOT.

Run the HTTP integration suite and the QuerySpec suite when changing these clients. CI enforces full line/branch coverage for the HTTP transport/CRUD layer and separately for the query layer.

## Query specifications

See [Craft.QuerySpec](../../Core/Craft.QuerySpec/README.md) for repository registration, server projections and bounded HTTP search, count and existence.
