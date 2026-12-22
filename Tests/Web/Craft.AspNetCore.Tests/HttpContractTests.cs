using System.Net;
using System.Text.Json;
using Craft.AspNetCore.Errors;
using Craft.AspNetCore.Results;
using Craft.Core.Results;
using Craft.Domain.Exceptions.Domain;
using Craft.Domain.Exceptions.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.AspNetCore.Tests;

public sealed class HttpContractTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ErrorKind.Validation, 400)]
    [InlineData(ErrorKind.NotFound, 404)]
    [InlineData(ErrorKind.Unauthorized, 401)]
    [InlineData(ErrorKind.Forbidden, 403)]
    [InlineData(ErrorKind.Conflict, 409)]
    [InlineData(ErrorKind.Unavailable, 503)]
    [InlineData(ErrorKind.Timeout, 504)]
    [InlineData(ErrorKind.Failure, 500)]
    public async Task Result_ProducesSameSafeProblemInMvcAndMinimalApi(ErrorKind kind, int status)
    {
        await using WebApplication app = await StartAsync();
        using HttpClient client = app.GetTestClient();

        foreach (string route in new[] { "minimal", "mvc" })
        {
            using HttpResponseMessage response = await client.GetAsync($"/{route}/failure/{kind}", Token);
            Assert.Equal(status, (int)response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.True(response.Headers.CacheControl?.NoStore);
            using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
            JsonElement problem = document.RootElement;
            Assert.Equal(status, problem.GetProperty("status").GetInt32());
            Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));

            if (status < 500)
                Assert.Equal("catalog.invalid", problem.GetProperty("errorCodes")[0].GetString());
            else
            {
                Assert.False(problem.TryGetProperty("errorCodes", out _));
                Assert.DoesNotContain("private", problem.GetRawText());
            }
        }
    }

    [Theory]
    [InlineData("minimal")]
    [InlineData("mvc")]
    public async Task Success_PreservesNullAndEmptyResults(string route)
    {
        await using WebApplication app = await StartAsync();
        using HttpClient client = app.GetTestClient();

        using HttpResponseMessage response = await client.GetAsync($"/{route}/success", Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"item\"", await response.Content.ReadAsStringAsync(Token));

        using HttpResponseMessage nullResponse = await client.GetAsync($"/{route}/null", Token);
        Assert.Equal(HttpStatusCode.OK, nullResponse.StatusCode);
        Assert.Equal("null", await nullResponse.Content.ReadAsStringAsync(Token));

        using HttpResponseMessage empty = await client.GetAsync($"/{route}/empty", Token);
        Assert.Equal(HttpStatusCode.NoContent, empty.StatusCode);
    }

    [Theory]
    [InlineData("minimal")]
    [InlineData("mvc")]
    public async Task Validation_GroupsTargetsAndHidesLosingErrorKinds(string route)
    {
        await using WebApplication app = await StartAsync();
        using HttpClient client = app.GetTestClient();

        using HttpResponseMessage response = await client.GetAsync($"/{route}/validation", Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        JsonElement errors = document.RootElement.GetProperty("errors");
        Assert.Equal(2, errors.GetProperty("name").GetArrayLength());
        Assert.Equal("Invalid input.", errors.GetProperty("")[0].GetString());

        using HttpResponseMessage mixed = await client.GetAsync($"/{route}/mixed", Token);
        Assert.Equal(HttpStatusCode.Forbidden, mixed.StatusCode);
        string body = await mixed.Content.ReadAsStringAsync(Token);
        Assert.DoesNotContain("catalog.invalid", body);
        Assert.Contains("catalog.denied", body);
    }

    [Theory]
    [InlineData("validation", 400)]
    [InlineData("throttle", 429)]
    [InlineData("notfound", 404)]
    [InlineData("badrequest", 400)]
    [InlineData("mapped-server", 502)]
    [InlineData("mapped-invalid", 500)]
    [InlineData("server", 503)]
    [InlineData("unknown", 500)]
    [InlineData("cancel", 500)]
    [InlineData("mapped", 422)]
    public async Task ExceptionHandler_UsesKnownStatusesWithoutLeakingDiagnostics(string scenario, int status)
    {
        await using WebApplication app = await StartAsync();
        using HttpClient client = app.GetTestClient();

        using HttpResponseMessage response = await client.GetAsync($"/throw/{scenario}", Token);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        string body = await response.Content.ReadAsStringAsync(Token);
        Assert.DoesNotContain("private", body);
        using JsonDocument document = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrEmpty(document.RootElement.GetProperty("traceId").GetString()));

        if (scenario == "validation")
            Assert.Equal("Required", document.RootElement.GetProperty("errors").GetProperty("name")[0].GetString());

        if (scenario == "badrequest")
            Assert.Equal("Invalid input.", document.RootElement.GetProperty("messages")[0].GetString());

        if (scenario == "throttle")
            Assert.Equal(TimeSpan.FromSeconds(30), response.Headers.RetryAfter?.Delta);
    }

    [Fact]
    public async Task Registration_IsIdempotentAndHandlerPreservesRequestCancellation()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddCraftAspNetCore();
        services.AddCraftAspNetCore();
        await using ServiceProvider provider = services.BuildServiceProvider();
        IExceptionHandler handler = Assert.Single(provider.GetServices<IExceptionHandler>());
        DefaultHttpContext context = new() { RequestAborted = new CancellationToken(true) };

        Assert.False(await handler.TryHandleAsync(context, new OperationCanceledException(), Token));
        Assert.Equal(200, context.Response.StatusCode);
        Assert.Throws<ArgumentNullException>(() => AspNetCoreRegistration.AddCraftAspNetCore(null!));

        context.RequestAborted = CancellationToken.None;
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        Assert.False(await handler.TryHandleAsync(context, new InvalidOperationException(), Token));
    }

    [Fact]
    public void ResultAdapters_RejectNullArguments()
    {
        Assert.Throws<ArgumentNullException>(() => ((Result)null!).ToHttpResult());
        Assert.Throws<ArgumentNullException>(() => ((Result)null!).ToActionResult());
        Assert.Throws<ArgumentNullException>(() => ((Result<string>)null!).ToHttpResult());
        Assert.Throws<ArgumentNullException>(() => ((Result<string>)null!).ToActionResult());
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private static async Task<WebApplication> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddCraftAspNetCore();
        builder.Services.AddSingleton<ICraftExceptionMapper, TestExceptionMapper>();
        builder.Services.AddControllers().AddApplicationPart(typeof(ContractController).Assembly);
        WebApplication app = builder.Build();

        app.UseExceptionHandler();
        app.MapControllers();
        app.MapGet("/minimal/failure/{kind}", (ErrorKind kind) => ContractOutcomes.Failure(kind).ToHttpResult());
        app.MapGet("/minimal/success", () => Result<string>.Success("item").ToHttpResult());
        app.MapGet("/minimal/null", () => Result<string?>.Success(null).ToHttpResult());
        app.MapGet("/minimal/empty", () => Result.Success().ToHttpResult());
        app.MapGet("/minimal/validation", () => ContractOutcomes.Validation().ToHttpResult());
        app.MapGet("/minimal/mixed", () => ContractOutcomes.Mixed().ToHttpResult());
        app.MapGet("/throw/{scenario}", (string scenario) => Throw(scenario));
        await app.StartAsync(Token);

        return app;
    }

    private static Microsoft.AspNetCore.Http.IResult Throw(string scenario)
        => throw scenario switch
        {
            "validation" => new ModelValidationException(new Dictionary<string, string[]> { ["name"] = ["Required"] }),
            "throttle" => new TooManyRequestsException(30),
            "notfound" => new NotFoundException("Not found."),
            "badrequest" => new BadRequestException("Invalid.", errors: ["Invalid input."]),
            "mapped-server" => new TimeoutException("private"),
            "mapped-invalid" => new InvalidCastException("private"),
            "server" => new ServiceUnavailableException("private"),
            "cancel" => new OperationCanceledException("private"),
            "mapped" => new FormatException("private"),
            _ => new InvalidOperationException("private")
        };

    private sealed class TestExceptionMapper : ICraftExceptionMapper
    {
        public ProblemDetails? Map(Exception exception)
            => exception switch
            {
                FormatException => new ProblemDetails { Status = 422, Title = "Invalid format." },
                TimeoutException => new ProblemDetails { Status = 502, Detail = "private" },
                InvalidCastException => new ProblemDetails { Status = 200, Detail = "private" },
                _ => null
            };
    }
}

[ApiController]
[Route("mvc")]
public sealed class ContractController : ControllerBase
{
    [HttpGet("failure/{kind}")]
    public ActionResult<string> Failure(ErrorKind kind) => ContractOutcomes.Failure(kind).ToActionResult();

    [HttpGet("success")]
    public ActionResult<string> Success() => Result<string>.Success("item").ToActionResult();

    [HttpGet("null")]
    public ActionResult<string?> Null() => Result<string?>.Success(null).ToActionResult();

    [HttpGet("empty")]
    public ActionResult EmptyOutcome() => Result.Success().ToActionResult();

    [HttpGet("validation")]
    public ActionResult Validation() => ContractOutcomes.Validation().ToActionResult();

    [HttpGet("mixed")]
    public ActionResult Mixed() => ContractOutcomes.Mixed().ToActionResult();
}

internal static class ContractOutcomes
{
    internal static Result<string> Failure(ErrorKind kind)
        => Result<string>.Failure(new Error("catalog.invalid", "private", kind));

    internal static Result Validation()
        => Result.Failure([
            new Error("name.required", "Required.", ErrorKind.Validation, "name"),
            new Error("name.length", "Too long.", ErrorKind.Validation, "name"),
            new Error("input.invalid", "Invalid input.", ErrorKind.Validation)]);

    internal static Result Mixed()
        => Result.Failure([
            new Error("catalog.invalid", "private", ErrorKind.Validation),
            new Error("catalog.denied", "Access denied.", ErrorKind.Forbidden)]);
}
