using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Craft.AspNetCore.Logging;

internal sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger,
    IOptionsMonitor<RequestLoggingOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        RequestLoggingOptions settings = options.CurrentValue;
        string correlationId = GetCorrelationId(context);

        if (settings.EmitCorrelationHeader && !context.Response.HasStarted)
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[RequestLoggingOptions.CorrelationHeaderName] = correlationId;
                return Task.CompletedTask;
            });
        }

        Dictionary<string, object?> scope = new() { ["CorrelationId"] = correlationId };
        if (Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity)
        {
            scope["DistributedTraceId"] = activity.TraceId.ToHexString();
            scope["DistributedSpanId"] = activity.SpanId.ToHexString();
        }

        using IDisposable? loggingScope = logger.BeginScope(scope);
        long started = Stopwatch.GetTimestamp();
        string outcome = "Faulted";

        try
        {
            await next(context);
            outcome = context.RequestAborted.IsCancellationRequested ? "Aborted" : "Completed";
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            outcome = "Aborted";
            throw;
        }
        finally
        {
            int? status = outcome == "Completed" || context.Response.HasStarted ? context.Response.StatusCode : null;
            if (settings.LogSuccessfulRequests || outcome != "Completed" || status >= 400)
            {
                LogLevel level = outcome == "Faulted" || status >= 500 ? LogLevel.Error
                    : status >= 400 ? LogLevel.Warning : LogLevel.Information;

                if (logger.IsEnabled(level))
                    logger.Log(level, new EventId(2400, "CraftRequestCompleted"),
                        "HTTP {Method} {RouteTemplate}; status {StatusCode}; duration {ElapsedMilliseconds:F2} ms; {Outcome}; correlation {CorrelationId}",
                        SafeMethod(context.Request.Method), GetRouteTemplate(context, settings), status,
                        Stopwatch.GetElapsedTime(started).TotalMilliseconds, outcome, correlationId);
            }
        }
    }

    private static string GetCorrelationId(HttpContext context)
    {
        string id = context.TraceIdentifier;
        if (id is { Length: > 0 and <= 128 }
            && id.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or ':' or '.'))
            return id;

        context.TraceIdentifier = Guid.NewGuid().ToString("N");
        return context.TraceIdentifier;
    }

    private static string SafeMethod(string method)
        => method is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS" or "CONNECT" or "TRACE"
            ? method : "OTHER";

    private static string GetRouteTemplate(HttpContext context, RequestLoggingOptions settings)
    {
        if (!settings.IncludeRouteTemplate)
            return "(disabled)";

        RouteEndpoint? endpoint = context.Features.Get<IExceptionHandlerFeature>()?.Endpoint as RouteEndpoint
            ?? context.GetEndpoint() as RouteEndpoint;

        string? template = endpoint?.RoutePattern.RawText;
        return template is { Length: > 0 and <= 256 } && !template.Any(char.IsControl) ? template : "(unmatched)";
    }
}
