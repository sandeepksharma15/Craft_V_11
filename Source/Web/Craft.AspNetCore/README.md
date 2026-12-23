# Craft.AspNetCore

Shared ASP.NET Core 11 integration for MVC and minimal APIs. Depends only on the ASP.NET shared
framework, Craft.Core and Craft.Domain, not EF, controllers, Identity, Mapster or a Swagger package.

## Consumer setup

```csharp
builder.Services.AddCraftAspNetCore(); // AddCraftControllers() already does this.
var app = builder.Build();
app.UseExceptionHandler();
// Configure the application's authentication, authorization and other policies.
app.MapControllers();
```

Use this registration repeatedly or before/after AddCraftControllers without duplicating handlers.
Register any specialized framework IExceptionHandler before the shared fallback. Optional
integrations can instead register singleton, thread-safe ICraftExceptionMapper classifiers;
the shared handler takes the first non-null mapping, independent of whether
AddCraftAspNetCore or AddCraftControllers was invoked first. Never inspect provider error strings.

## Application results

```csharp
using Craft.AspNetCore.Results;
using Craft.Core.Results;

// MVC: return result.ToActionResult();
// Minimal API: return result.ToHttpResult();
Result<string> result = Result<string>.Failure(
    new Error("name.required", "Name is required.", ErrorKind.Validation, "name"));
```

Non-generic success returns 204; generic success returns 200 with a JSON payload (including
a JSON null for nullable success). Creation, redirects, file/stream responses and protocol-specific
headers use native endpoint results directly. There is no response envelope.

| ErrorKind | HTTP status |
| --- | --- |
| Validation | 400 |
| NotFound | 404 |
| Unauthorized | 401 |
| Forbidden | 403 |
| Conflict | 409 |
| Unavailable | 503 |
| Timeout | 504 (operation/dependency timeout, not a client request-body timeout) |
| Failure | 500 |

Mixed failures choose the first kind in the explicit order Failure, Unavailable, Timeout,
Unauthorized, Forbidden, Conflict, NotFound, Validation. Only the winning kind's errors are
represented externally; authorization or infrastructure failure cannot expose losing validation
or lookup details. Validation messages are grouped by field (empty key for general errors).
The `errorCodes` extension is a deduplicated array of application codes for the winning 4xx kind;
5xx details and codes are intentionally hidden. Both paths emit application/problem+json,
a traceId and Cache-Control: no-store. Craft.HttpServices retains errorCodes as untrusted
problem extension data. Its existing status/validation mapping is unchanged.

The error codes and 4xx validation messages are public application contracts; never put diagnostics
or sensitive data in them. Use ASP.NET authentication challenge/forbid and authorization middleware
for scheme-specific challenges (including WWW-Authenticate), redirects and policy failures.
Expected application results do not invoke an authentication scheme.

## Exceptions

Unexpected exceptions (including runtime ArgumentException and non-request cancellation) produce
a generic 500. Actual request cancellation is not handled or written. Craft.Domain exceptions use
their existing fixed status and public ToErrorInfo() data, including validation fields and
Retry-After for throttling; 5xx messages/diagnostics are suppressed. Craft.Controllers registers an
EF-specific classifier for its existing 412 concurrency-race contract. Do not throw Craft 4xx
exceptions with internal diagnostic details. Prefer Result for expected business failures.

## Host policies

Use the framework directly. The shared registration does not silently choose application origins,
authorization schemes, rate-limiter keys, version negotiation, request limits or antiforgery rules.

```csharp
builder.Services.AddCors(options => options.AddPolicy("browser", policy => policy
    .WithOrigins("https://app.example")
    .WithMethods("GET", "POST", "PUT", "DELETE")
    .WithHeaders("Content-Type", "Authorization", "If-Match")
    .WithExposedHeaders("ETag", "Location", "Retry-After")));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("catalog", limit =>
    {
        limit.PermitLimit = 100;
        limit.Window = TimeSpan.FromMinutes(1);
        limit.QueueLimit = 0;
    });
});

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_048_576);
```

After exception handling and routing, use CORS before authentication/authorization; apply named
limits with RequireRateLimiting on endpoints and UseRateLimiter after routing (after authentication
when partitioning by user). Apply CORS with RequireCors on endpoint groups/controllers.
The single in-process limiter above is an example, not distributed per-user protection. Set
matching reverse-proxy/hosting request limits; TestServer does not prove Kestrel limits.

For cookie-authenticated MVC writes use the framework's AutoValidateAntiforgeryTokenAttribute
filter and issue tokens using IAntiforgery for the chosen browser flow. Configure AddAntiforgery
and UseAntiforgery after authentication/authorization for applicable minimal API endpoints,
and explicitly validate tokens on cookie-authenticated JSON writes. Do not enable credentials
or wildcard origins by default. CORS does not substitute for antiforgery or authorization.
Actual cookie sign-in and token flow stay with the later authentication/Blazor milestones.

For URL versioning, use explicit route groups (e.g. /api/v1) or versioned controller routes.
Retain existing CRUD routes. Adopt a version-negotiation package only for a demonstrated
consumer need; URL versioning does not itself implement negotiation, deprecation or version discovery.

OpenAPI uses the optional host package Microsoft.AspNetCore.OpenApi and native AddOpenApi / MapOpenApi.
Expose the document only in the intended environment or under an authorization policy. Explicitly
describe success/error response metadata on minimal endpoints returning IResult, as shown in the
[reference catalog](../../../Samples/Craft.Catalog/README.md). Generated OpenAPI schemas are tested
against actual catalog controller and minimal API DTOs. Native AOT/source-generated JSON for each
consumer still requires separate publish validation.

## Request logging (P2.4)

Opt in independently of the logger provider. With the normal ASP.NET host, no separate provider is required:

```csharp
builder.Services.AddCraftAspNetCore();
builder.Services.AddCraftRequestLogging(); // optional settings
var app = builder.Build();
app.UseCraftRequestLogging(); // before exception handling, routing, authorization and endpoints
app.UseExceptionHandler();
app.UseRouting();
// Authentication, tenancy, authorization and endpoint mappings.
```

The middleware reuses the server's existing `HttpContext.TraceIdentifier` (or generates a new
opaque ID if it cannot safely be used). It ignores an incoming X-Correlation-ID rather than
trusting a caller-supplied identifier. The response's X-Correlation-ID, the existing Craft
ProblemDetails traceId, and nested ILogger scopes share this ID. The host must not replace the
identifier later in the pipeline. Native W3C Activity trace/span IDs are not rewritten:
the scope additionally records DistributedTraceId/DistributedSpanId when available. They
identify distributed telemetry, not authorization or an audit identity. Use standard tracing for
outbound propagation; no custom correlation header is automatically sent by HttpServices.
A browser reading the custom response header needs an explicit CORS exposed-header policy.

A single structured completion event (CraftRequestCompleted, event ID 2400) records only the
normalized HTTP method, bounded server-declared route template (never raw path or route values),
selected response status, pipeline duration in milliseconds, outcome and correlation ID.
Unmatched or unavailable templates use a fixed placeholder. 1xx–3xx are Information, 4xx Warning,
5xx Error; escaping exceptions are Error and request aborts without a failure status Information.
An escaping fault/abort before response start has null status rather than a fabricated HTTP 500.
Handled exceptions report their actual selected status. The event measures the middleware pipeline,
not guaranteed delivery to the client. It never reads or replaces a request/response stream and
does not record bodies, raw headers, query values, claims, tenant IDs, filenames or exception details.
The shared exception handler emits status, correlation and exception type, not the raw exception
object/message. Specialized diagnostics and stack traces require deliberate secure host policy.

```csharp
builder.Services.AddCraftRequestLogging(options =>
{
    options.LogSuccessfulRequests = false;
    options.IncludeRouteTemplate = false;
    options.EmitCorrelationHeader = false;
});
```

These switches are independent; the scope remains available even when successful completion
events or the response header are disabled. Use the host's native category/severity filters to
disable all completion events (`Craft.AspNetCore.Logging.RequestLoggingMiddleware`).
Do not enable overlapping ASP.NET HTTP body logging or Serilog request-logging middleware if
you want exactly one safe completion event. The opt-in Craft events do not sanitize other framework,
database, third-party or application log messages or configured activity baggage/enrichers.
The host owns those filters, sink redaction, authentication, log retention and access controls.

The separate optional [Craft.Logging](../../Infrastructure/Craft.Logging/README.md) package
configures Serilog, without forcing it on consumers of controllers, tenancy or identity.
