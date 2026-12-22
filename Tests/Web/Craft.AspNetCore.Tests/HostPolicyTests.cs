using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.AspNetCore.Tests;

public sealed class HostPolicyTests
{
    [Fact]
    public async Task ExplicitCorsAndRateLimit_ProtectVersionedRouteWithoutGlobalDefaults()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddCraftAspNetCore();
        builder.Services.AddCors(options => options.AddPolicy("catalog", policy => policy
            .WithOrigins("https://catalog.example")
            .WithMethods("GET")
            .WithExposedHeaders("ETag", "Location", "Retry-After")));
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddFixedWindowLimiter("read", limit =>
            {
                limit.PermitLimit = 2;
                limit.Window = TimeSpan.FromMinutes(10);
                limit.QueueLimit = 0;
            });
        });

        await using WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseRouting();
        app.UseCors();
        app.UseRateLimiter();
        app.MapGroup("/api/v1")
            .RequireCors("catalog")
            .RequireRateLimiting("read")
            .MapGet("/item", (HttpContext context) =>
            {
                context.Response.Headers.ETag = "\"version\"";
                return TypedResults.Ok("item");
            });
        await app.StartAsync(token);
        using HttpClient client = app.GetTestClient();

        using HttpRequestMessage allowed = new(HttpMethod.Get, "/api/v1/item");
        allowed.Headers.Add("Origin", "https://catalog.example");
        using HttpResponseMessage response = await client.SendAsync(allowed, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("https://catalog.example", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains("ETag", string.Join(",", response.Headers.GetValues("Access-Control-Expose-Headers")));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));

        using HttpRequestMessage denied = new(HttpMethod.Get, "/api/v1/item");
        denied.Headers.Add("Origin", "https://untrusted.example");
        using HttpResponseMessage deniedResponse = await client.SendAsync(denied, token);
        Assert.False(deniedResponse.Headers.Contains("Access-Control-Allow-Origin"));

        using HttpResponseMessage limited = await client.GetAsync("/api/v1/item", token);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }
}
