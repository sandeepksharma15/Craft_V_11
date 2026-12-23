using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Craft.AspNetCore.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Craft.AspNetCore.Tests;

public sealed class RequestLoggingTests
{
    private const string MiddlewareCategory = "Craft.AspNetCore.Logging.RequestLoggingMiddleware";
    private const string HandlerCategory = "Craft.AspNetCore.Errors.CraftExceptionHandler";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RequestLogging_UsesServerCorrelationAndMetadataWithoutReadingBodiesOrSecrets()
    {
        RecordingProvider logs = new();
        await using WebApplication app = await StartAsync(logs);
        using HttpClient client = app.GetTestClient();
        using HttpRequestMessage request = new(HttpMethod.Post, "/items/private-route?token=private-query");
        request.Headers.Add("Authorization", "Bearer private-token");
        request.Headers.Add("Cookie", "private-cookie");
        request.Headers.Add("X-Tenant", "private-tenant");
        request.Headers.Add(RequestLoggingOptions.CorrelationHeaderName, "private-spoof");
        request.Content = new StringContent("private-body");
        using HttpResponseMessage response = await client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("private-body", await response.Content.ReadAsStringAsync(Token));
        string correlationId = GetCorrelation(response);
        Assert.NotEqual("private-spoof", correlationId);
        Assert.NotEqual("private-response-header", correlationId);

        LogEntry completed = Assert.Single(logs.Entries, entry => entry.Category == MiddlewareCategory);
        Assert.Equal("CraftRequestCompleted", completed.EventId.Name);
        Assert.Equal(LogLevel.Information, completed.Level);
        Assert.Equal("POST", completed.Properties["Method"]);
        Assert.Equal("/items/{id}", completed.Properties["RouteTemplate"]);
        Assert.Equal(201, completed.Properties["StatusCode"]);
        Assert.Equal("Completed", completed.Properties["Outcome"]);
        Assert.Equal(correlationId, completed.Properties["CorrelationId"]);
        Assert.Equal(correlationId, completed.Scope["CorrelationId"]);
        Assert.True(Assert.IsType<double>(completed.Properties["ElapsedMilliseconds"]) >= 0);
        Assert.DoesNotContain("private-", completed.Message);
        Assert.Null(completed.Exception);

        LogEntry downstream = Assert.Single(logs.Entries, entry => entry.Message == "Endpoint reached");
        Assert.Equal(correlationId, downstream.Scope["CorrelationId"]);
        Assert.DoesNotContain("private-", string.Join(" ", completed.Properties.Values));
    }

    [Fact]
    public async Task RequestLogging_HandledExceptionAndMissingRouteHaveSafeStatusAndCorrelation()
    {
        RecordingProvider logs = new();
        await using WebApplication app = await StartAsync(logs);
        using HttpClient client = app.GetTestClient();

        using HttpResponseMessage failed = await client.GetAsync("/fail/private-route", Token);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        string correlation = GetCorrelation(failed);
        using JsonDocument problem = JsonDocument.Parse(await failed.Content.ReadAsStringAsync(Token));
        Assert.Equal(correlation, problem.RootElement.GetProperty("traceId").GetString());
        LogEntry handler = Assert.Single(logs.Entries, entry => entry.Category == HandlerCategory);
        Assert.Null(handler.Exception);
        Assert.Equal("InvalidOperationException", handler.Properties["ExceptionType"]);
        Assert.Equal(correlation, handler.Properties["CorrelationId"]);
        Assert.DoesNotContain("private-", handler.Message);

        LogEntry completion = Assert.Single(logs.Entries, entry => entry.Category == MiddlewareCategory);
        Assert.Equal(LogLevel.Error, completion.Level);
        Assert.Equal(500, completion.Properties["StatusCode"]);
        Assert.Equal("/fail/{id}", completion.Properties["RouteTemplate"]);
        Assert.Equal(correlation, completion.Properties["CorrelationId"]);
        Assert.Null(completion.Exception);

        using HttpResponseMessage missing = await client.GetAsync("/private-unmatched?data=private-query", Token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        LogEntry notFound = Assert.Single(logs.Entries, entry => entry.Category == MiddlewareCategory
            && entry.Properties["StatusCode"] is 404);
        Assert.Equal("(unmatched)", notFound.Properties["RouteTemplate"]);
        Assert.Equal(LogLevel.Warning, notFound.Level);
        Assert.DoesNotContain("private-", notFound.Message);
    }

    [Fact]
    public async Task RequestLogging_OptionsSuppressSuccessfulEventsAndResponseHeaderNotScope()
    {
        RecordingProvider logs = new();
        await using WebApplication app = await StartAsync(logs, options =>
        {
            options.LogSuccessfulRequests = false;
            options.IncludeRouteTemplate = false;
            options.EmitCorrelationHeader = false;
        });
        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage success = await client.GetAsync("/success", Token);

        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        Assert.False(success.Headers.Contains(RequestLoggingOptions.CorrelationHeaderName));
        Assert.DoesNotContain(logs.Entries, entry => entry.Category == MiddlewareCategory);
        LogEntry downstream = Assert.Single(logs.Entries, entry => entry.Message == "Endpoint reached");
        Assert.False(string.IsNullOrEmpty(Assert.IsType<string>(downstream.Scope["CorrelationId"])));

        using HttpResponseMessage invalid = await client.GetAsync("/invalid", Token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.False(invalid.Headers.Contains(RequestLoggingOptions.CorrelationHeaderName));
        LogEntry entry = Assert.Single(logs.Entries, entry => entry.Category == MiddlewareCategory);
        Assert.Equal("(disabled)", entry.Properties["RouteTemplate"]);
        Assert.Equal(LogLevel.Warning, entry.Level);
    }

    [Fact]
    public async Task RequestLogging_ConcurrentRequestsDoNotLeakScopes()
    {
        RecordingProvider logs = new();
        await using WebApplication app = await StartAsync(logs);
        using HttpClient client = app.GetTestClient();

        Task<HttpResponseMessage> first = client.GetAsync("/success", Token);
        Task<HttpResponseMessage> second = client.GetAsync("/success", Token);
        using HttpResponseMessage a = await first;
        using HttpResponseMessage b = await second;
        string firstId = GetCorrelation(a);
        string secondId = GetCorrelation(b);
        Assert.NotEqual(firstId, secondId);

        LogEntry[] downstream = logs.Entries.Where(entry => entry.Message == "Endpoint reached").ToArray();
        Assert.Equal(2, downstream.Length);
        Assert.Contains(downstream, entry => Equals(firstId, entry.Scope["CorrelationId"]));
        Assert.Contains(downstream, entry => Equals(secondId, entry.Scope["CorrelationId"]));
        app.Services.GetRequiredService<ILogger<RequestLoggingTests>>().LogInformation("Outside request");
        LogEntry outside = Assert.Single(logs.Entries, entry => entry.Message == "Outside request");
        Assert.False(outside.Scope.ContainsKey("CorrelationId"));
    }

    [Theory]
    [InlineData(false, false, "Faulted", LogLevel.Error)]
    [InlineData(true, false, "Aborted", LogLevel.Information)]
    [InlineData(false, true, "Completed", LogLevel.Information)]
    [InlineData(true, true, "Aborted", LogLevel.Information)]
    public async Task RequestLogging_RecordsEscapingFaultsAndCancellationWithoutInventingStatus(
        bool aborted, bool returns, string outcome, LogLevel level)
    {
        RecordingProvider logs = new();
        using ServiceProvider provider = CreateProvider(logs);
        InvalidOperationException failure = new("private-failure");
        ApplicationBuilder builder = new(provider);
        builder.UseCraftRequestLogging();
        builder.Run(_ => returns ? Task.CompletedTask : aborted
            ? Task.FromException(new OperationCanceledException("private-cancel"))
            : Task.FromException(failure));
        RequestDelegate pipeline = builder.Build();
        DefaultHttpContext context = new()
        {
            RequestServices = provider,
            RequestAborted = new CancellationToken(aborted)
        };
        context.TraceIdentifier = "invalid\r\nheader";
        context.Request.Method = "private-method";

        if (returns)
            await pipeline(context);
        else if (aborted)
            await Assert.ThrowsAsync<OperationCanceledException>(() => pipeline(context));
        else
            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline(context)));

        LogEntry completion = Assert.Single(logs.Entries, entry => entry.Category == MiddlewareCategory);
        Assert.Equal(outcome, completion.Properties["Outcome"]);
        Assert.Equal(level, completion.Level);
        Assert.Equal(outcome == "Completed" ? 200 : (int?)null, completion.Properties["StatusCode"]);
        Assert.Equal("OTHER", completion.Properties["Method"]);
        Assert.True(Guid.TryParseExact(context.TraceIdentifier, "N", out _));
        Assert.Equal(context.TraceIdentifier, completion.Properties["CorrelationId"]);
        Assert.Null(completion.Exception);
        Assert.DoesNotContain("private-", completion.Message);
    }

    [Fact]
    public async Task RequestLogging_StartedResponsePreservesStatusAndW3CActivity()
    {
        RecordingProvider logs = new();
        using ServiceProvider provider = CreateProvider(logs);
        ApplicationBuilder builder = new(provider);
        builder.UseCraftRequestLogging();
        builder.Run(_ => Task.FromException(new OperationCanceledException("private-non-request-cancel")));
        DefaultHttpContext context = new() { RequestServices = provider };
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature { StatusCode = 202 });
        context.TraceIdentifier = new string('a', 129);
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(new string('a', 257)),
            0, EndpointMetadataCollection.Empty, "private-display-name"));

        using Activity activity = new Activity("test").SetIdFormat(ActivityIdFormat.W3C).Start();
        await Assert.ThrowsAsync<OperationCanceledException>(() => builder.Build()(context));

        LogEntry completion = Assert.Single(logs.Entries, entry => entry.Category == MiddlewareCategory);
        Assert.Equal("Faulted", completion.Properties["Outcome"]);
        Assert.Equal(202, completion.Properties["StatusCode"]);
        Assert.Equal("(unmatched)", completion.Properties["RouteTemplate"]);
        Assert.Equal(activity.TraceId.ToHexString(), completion.Scope["DistributedTraceId"]);
        Assert.Equal(activity.SpanId.ToHexString(), completion.Scope["DistributedSpanId"]);
        Assert.False(context.Response.Headers.ContainsKey(RequestLoggingOptions.CorrelationHeaderName));
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    [InlineData("CONNECT")]
    [InlineData("TRACE")]
    public async Task RequestLogging_StandardMethodsAndValidServerIdentifierArePreserved(string method)
    {
        RecordingProvider logs = new();
        using ServiceProvider provider = CreateProvider(logs);
        ApplicationBuilder builder = new(provider);
        builder.UseCraftRequestLogging();
        builder.Run(_ => Task.CompletedTask);
        DefaultHttpContext context = new() { RequestServices = provider };
        context.TraceIdentifier = "host-1_2:3.4";
        context.Request.Method = method;
        await builder.Build()(context);

        LogEntry entry = Assert.Single(logs.Entries, entry => entry.Category == MiddlewareCategory);
        Assert.Equal(method, entry.Properties["Method"]);
        Assert.Equal("host-1_2:3.4", entry.Properties["CorrelationId"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/invalid\nroute")]
    public async Task RequestLogging_UnusableTemplateAndEmptyIdentifierAreReplaced(string template)
    {
        RecordingProvider logs = new();
        using ServiceProvider provider = CreateProvider(logs);
        ApplicationBuilder builder = new(provider);
        builder.UseCraftRequestLogging();
        builder.Run(_ => Task.CompletedTask);
        DefaultHttpContext context = new() { RequestServices = provider };
        context.TraceIdentifier = string.Empty;
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(template),
            0, EndpointMetadataCollection.Empty, "private-display-name"));

        await builder.Build()(context);

        LogEntry entry = Assert.Single(logs.Entries, entry => entry.Category == MiddlewareCategory);
        Assert.True(Guid.TryParseExact(context.TraceIdentifier, "N", out _));
        Assert.Equal("(unmatched)", entry.Properties["RouteTemplate"]);
    }

    [Fact]
    public async Task RequestLogging_RespectsNativeCategoryFiltersAndNullGuards()
    {
        Assert.Throws<ArgumentNullException>(() => RequestLoggingRegistration.AddCraftRequestLogging(null!));
        Assert.Throws<ArgumentNullException>(() => RequestLoggingExtensions.UseCraftRequestLogging(null!));

        RecordingProvider logs = new();
        using ServiceProvider provider = CreateProvider(logs, LogLevel.None);
        ApplicationBuilder builder = new(provider);
        builder.UseCraftRequestLogging();
        builder.Run(_ => Task.CompletedTask);
        DefaultHttpContext context = new() { RequestServices = provider };
        await builder.Build()(context);
        Assert.Empty(logs.Entries);
    }

    private static ServiceProvider CreateProvider(RecordingProvider logs, LogLevel minimum = LogLevel.Trace)
    {
        ServiceCollection services = new();
        services.AddLogging(builder => builder.SetMinimumLevel(minimum).AddProvider(logs));
        services.AddCraftRequestLogging();
        return services.BuildServiceProvider();
    }

    private static string GetCorrelation(HttpResponseMessage response)
        => Assert.Single(response.Headers.GetValues(RequestLoggingOptions.CorrelationHeaderName));

    private static async Task<WebApplication> StartAsync(RecordingProvider logs, Action<RequestLoggingOptions>? configure = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().SetMinimumLevel(LogLevel.Trace).AddProvider(logs);
        builder.Services.AddCraftAspNetCore().AddCraftRequestLogging(configure);
        WebApplication app = builder.Build();
        app.UseCraftRequestLogging();
        app.UseCraftRequestLogging();
        app.UseExceptionHandler();
        app.UseRouting();
        app.MapPost("/items/{id}", async (HttpContext context, ILogger<RequestLoggingTests> logger, CancellationToken cancellationToken) =>
        {
            using StreamReader reader = new(context.Request.Body);
            string body = await reader.ReadToEndAsync(cancellationToken);
            logger.LogInformation("Endpoint reached");
            context.Response.Headers[RequestLoggingOptions.CorrelationHeaderName] = "private-response-header";
            context.Response.StatusCode = StatusCodes.Status201Created;
            await context.Response.WriteAsync(body, cancellationToken);
        });
        app.MapGet("/fail/{id}", (string id) => ResultFailure());
        app.MapGet("/success", async (ILogger<RequestLoggingTests> logger, CancellationToken cancellationToken) =>
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogInformation("Endpoint reached");
            return TypedResults.Ok();
        });
        app.MapGet("/invalid", () => TypedResults.BadRequest());
        await app.StartAsync(Token);
        return app;
    }

    private static string ResultFailure() => throw new InvalidOperationException("private-error");

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed record LogEntry(string Category, LogLevel Level, EventId EventId, string Message, Exception? Exception,
        Dictionary<string, object?> Properties, Dictionary<string, object?> Scope);

    private sealed class RecordingProvider : ILoggerProvider, ISupportExternalScope
    {
        private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

        public ConcurrentQueue<LogEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this, categoryName);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        public void Dispose() { }

        private sealed class RecordingLogger(RecordingProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner._scopes.Push(state);

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Dictionary<string, object?> properties = new();
                AddProperties(state, properties);
                Dictionary<string, object?> scope = new();
                owner._scopes.ForEachScope(AddProperties, scope);
                owner.Entries.Enqueue(new(category, logLevel, eventId, formatter(state, exception), exception, properties, scope));
            }

            private static void AddProperties(object? state, Dictionary<string, object?> properties)
            {
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    foreach (KeyValuePair<string, object?> pair in pairs)
                        properties[pair.Key] = pair.Value;
                }
            }
        }
    }
}
