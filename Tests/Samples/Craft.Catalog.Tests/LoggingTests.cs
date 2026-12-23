using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Craft.AspNetCore.Logging;
using Craft.Auditing.Model;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Craft.Catalog.Tests;

public sealed class LoggingTests
{
    [Fact]
    public async Task Catalog_SerilogRequestEventProblemAndAuditShareServerCorrelation()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingSink sink = new();
        await using CatalogSession catalog = await CatalogSession.StartAsync(
            logger => logger.MinimumLevel.Information().WriteTo.Sink(sink), cancellationToken: token);
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/products?secret=private-query");
        request.Content = JsonContent.Create(new ProductInput("private-product", "Music", 3500));
        request.Headers.Add(RequestLoggingOptions.CorrelationHeaderName, "private-correlation");
        using HttpResponseMessage created = await catalog.Client.SendAsync(request, token);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        string correlationId = Assert.Single(created.Headers.GetValues(RequestLoggingOptions.CorrelationHeaderName));
        Assert.NotEqual("private-correlation", correlationId);
        LogEvent entry = FindRequest(sink, correlationId);
        Assert.Equal(201, Assert.IsType<ScalarValue>(entry.Properties["StatusCode"]).Value);
        Assert.Null(entry.Exception);
        Assert.DoesNotContain("private-", entry.RenderMessage());

        await using AsyncServiceScope scope = catalog.Services.CreateAsyncScope();
        CatalogDbContext context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        List<AuditTrail> audits = await context.AuditTrails.AsNoTracking().ToListAsync(token);
        Assert.Equal(correlationId, Assert.Single(audits).CorrelationId);

        using HttpResponseMessage missing = await catalog.Client.GetAsync("/api/v1/catalog/quotes/-1?quantity=1", token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        string missingId = Assert.Single(missing.Headers.GetValues(RequestLoggingOptions.CorrelationHeaderName));
        using JsonDocument problem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync(token));
        Assert.Equal(missingId, problem.RootElement.GetProperty("traceId").GetString());
        Assert.NotEqual(correlationId, missingId);
        LogEvent notFound = FindRequest(sink, missingId);
        Assert.Equal(LogEventLevel.Warning, notFound.Level);
        Assert.Equal(404, Assert.IsType<ScalarValue>(notFound.Properties["StatusCode"]).Value);
        Assert.Equal("/api/v1/catalog/quotes/{id:int}", Assert.IsType<ScalarValue>(notFound.Properties["RouteTemplate"]).Value);
    }

    private static LogEvent FindRequest(RecordingSink sink, string correlationId)
        => Assert.Single(sink.Events, entry => entry.Properties.TryGetValue("SourceContext", out LogEventPropertyValue? category)
            && category is ScalarValue { Value: "Craft.AspNetCore.Logging.RequestLoggingMiddleware" }
            && entry.Properties.TryGetValue("CorrelationId", out LogEventPropertyValue? correlation)
            && correlation is ScalarValue { Value: string value } && value == correlationId);

    private sealed class RecordingSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }
}
