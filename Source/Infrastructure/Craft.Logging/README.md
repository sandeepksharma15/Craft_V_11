# Craft.Logging

Optional Serilog integration for .NET 11 generic hosts. Application and Craft code continue to use
`Microsoft.Extensions.Logging.ILogger<T>`, native scopes and the host's configuration.
No custom logger abstraction, global static logger setup, EF, audit, ASP.NET or UI dependency is
introduced. Other providers work without this package.

## Consumer setup

Reference Craft.Logging, then register the desired sinks in your application. For example,
reference `Serilog.Sinks.Console` and add the native Serilog configuration:

```json
{
  "Serilog": {
    "Using": [ "Serilog.Sinks.Console" ],
    "MinimumLevel": {
      "Default": "Information",
      "Override": {
        "Microsoft": "Warning",
        "System": "Warning"
      }
    },
    "WriteTo": [
      { "Name": "Console", "Args": {
        "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] [{CorrelationId}] {SourceContext} {Message:lj}{NewLine}{Exception}"
      } }
    ]
  }
}
```

```csharp
builder.Services.AddCraftSerilog(builder.Configuration);
```

Or supply a native configuration callback (for example, to register a code-selected sink):

```csharp
builder.Services.AddCraftSerilog(builder.Configuration, logger => logger.WriteTo.Console());
```

Choose one sink configuration approach, not both for the same sink. The callback runs after native
configuration; it can override defaults or add host-selected sinks. At least a Serilog section or
a configuration callback is required; the host is responsible for configuring a working sink.
The package does not install any sink or silently log to a file/remote service. Without a sink,
Serilog does not emit events. The default minimum is Information with Microsoft/System at Warning;
use Serilog's native category overrides to choose the actual filtering. Do not configure Serilog a
second time with AddSerilog, UseSerilog or another logger factory.

The optional registration uses Serilog's host-owned logger factory and native structured scopes,
preserving the process-static `Log.Logger`; do not route library calls through that static logger.
A generic host owns flushing/disposal of its selected logger. Events are not forwarded to the
previous Microsoft providers (avoid duplicate output); configure all required sinks explicitly.
Native Serilog settings may support level reload; sink replacement, shutdown/flush, rotation,
retention, delivery guarantees, backpressure and remote credential policies depend on the selected
sink and remain application/deployment responsibilities. Serilog configuration itself is trusted
host configuration: do not let untrusted clients select sinks, assemblies or enrichers.

## ASP.NET request diagnostics

Use [Craft.AspNetCore](../../Web/Craft.AspNetCore/README.md#request-logging-p24) for optional
provider-independent request correlation and completion events. It works with native Microsoft logging
or the selected Serilog sinks; no web middleware or authorization dependency lives here.

The application owns log messages and sink policy. Do not log request/response bodies, query strings,
raw paths, headers, claims, tokens, connection strings, exception messages with sensitive values or
personal data. Framework/third-party log categories, custom enrichers, traces/baggage, and application
messages are **not** automatically redacted by this registration. Review category levels and sinks,
restrict operational-log access and retention, and separate diagnostic events from transactional audit
and durable security records. Never use a correlation ID as authorization.

## Verification

```sh
dotnet test --project Tests/Infrastructure/Craft.Logging.Tests/Craft.Logging.Tests.csproj -c Release
dotnet test --project Tests/Web/Craft.AspNetCore.Tests/Craft.AspNetCore.Tests.csproj -c Release
dotnet test --project Tests/Samples/Craft.Catalog.Tests/Craft.Catalog.Tests.csproj -c Release
```

Tests verify native configuration, structured scopes, per-host sink isolation, disposal, duplicate
registration guards and request-level correlation without a provider dependency in Craft.AspNetCore.
Real sink outages, file permissions/rotation, deployment telemetry and application-specific redaction
must be validated against the chosen operational sink.
