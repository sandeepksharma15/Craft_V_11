using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Craft.Core.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Craft.MultiTenant.Tests;

public sealed class HttpScopeTests
{
    [Fact]
    public async Task ConcurrentRequests_EstablishIndependentScopesBeforeEndpointExecution()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentNullException>(() => ((IApplicationBuilder)null!).UseCraftMultiTenant<long>());
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddCraftHttpTenancy<long>("tenant");
        builder.Services.AddSingleton<ITenantStore<long>>(new InMemoryTenantStore<long>(
            [new(1, "a"), new(2, "b"), new(3, "disabled", false)]));
        builder.Services.AddScoped<ITenantAccessPolicy<long>, AccessPolicy>();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuthentication>("test", null);
        builder.Services.AddAuthorization();

        await using WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseRouting();
        app.UseAuthentication();
        app.UseCraftMultiTenant<long>();
        app.UseAuthorization();

        TaskCompletionSource both = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int arrived = 0;
        app.MapGet("/tenant", async (ICurrentTenant<long> current, CancellationToken cancellationToken) =>
        {
            if (Interlocked.Increment(ref arrived) == 2)
                both.TrySetResult();

            await both.Task.WaitAsync(cancellationToken);
            return current.TryGetId(out long id) ? id.ToString() : "missing";
        }).RequireTenant();
        app.MapGet("/public", (ICurrentTenant<long> current) => current.IsAvailable ? "tenant" : "none");
        await app.StartAsync(token);
        using HttpClient client = app.GetTestClient();

        using HttpRequestMessage first = Request("a", "a");
        using HttpRequestMessage second = Request("b", "b");
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        HttpResponseMessage[] responses = await Task.WhenAll(client.SendAsync(first, timeout.Token), client.SendAsync(second, timeout.Token));
        using HttpResponseMessage responseA = responses[0];
        using HttpResponseMessage responseB = responses[1];
        Assert.Equal("1", await responseA.Content.ReadAsStringAsync(token));
        Assert.Equal("2", await responseB.Content.ReadAsStringAsync(token));

        Assert.Equal("none", await client.GetStringAsync("/public", token));

        foreach (string candidate in new[] { "b", "unknown", "disabled", "", new string('x', 257) })
        {
            using HttpRequestMessage invalid = Request("a", candidate);
            using HttpResponseMessage denied = await client.SendAsync(invalid, token);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.Contains("tenant.unavailable", await denied.Content.ReadAsStringAsync(token));
        }

        using HttpResponseMessage unauthenticated = await client.GetAsync("/tenant", token);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
    }

    [Fact]
    public async Task RequiredTenant_WithoutMiddlewareFailsAuthorization()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddCraftHttpTenancy<long>("tenant");
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuthentication>("test", null);

        await using WebApplication app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/tenant", () => "should not run").RequireTenant();
        await app.StartAsync(token);
        using HttpClient client = app.GetTestClient();

        using HttpRequestMessage request = Request("a", "a");
        using HttpResponseMessage response = await client.SendAsync(request, token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static HttpRequestMessage Request(string actor, string candidate)
    {
        HttpRequestMessage request = new(HttpMethod.Get, "/tenant");
        request.Headers.Add("Test-Actor", actor);
        request.Headers.TryAddWithoutValidation("Test-Tenant", candidate);

        return request;
    }

    private sealed class AccessPolicy : ITenantAccessPolicy<long>
    {
        public ValueTask<bool> CanAccessAsync(ClaimsPrincipal user, TenantInfo<long> tenant, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(user.Identity?.Name == tenant.Identifier);
    }

    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("Test-Actor", out var actor))
                return Task.FromResult(AuthenticateResult.NoResult());

            ClaimsIdentity identity = new([new Claim(ClaimTypes.Name, actor.ToString())], Scheme.Name);
            if (Request.Headers.TryGetValue("Test-Tenant", out var candidate))
                identity.AddClaim(new Claim("tenant", candidate.ToString()));

            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
