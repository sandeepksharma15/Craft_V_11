using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Craft.Blazor;
using Craft.Catalog.Interactive.Security;
using Craft.Core.Results;
using Craft.HttpServices.Models;
using Craft.Permissions;
using Microsoft.JSInterop;

namespace Craft.Catalog.Tests;

public sealed class InteractiveClientTests
{
    private static readonly Uri _api = new("https://catalog.test/browser/api/main/");

    [Fact]
    public async Task Handler_SendsOnlyExplicitSameOriginJsonAndPreservesProblemStatusAndETag()
    {
        RecordingRuntime runtime = new(new(412, "application/problem+json", "\"version\"", Convert.ToBase64String("{}"u8)));
        using BrowserHttpMessageHandler transport = new(runtime, _api, "session") { AntiforgeryToken = "request-token" };
        using HttpClient client = new(transport) { BaseAddress = _api };
        using HttpRequestMessage request = new(HttpMethod.Put, "products/1")
        {
            Content = JsonContent.Create(new { Name = "Product" })
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue("\"original\""));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "should-not-forward");
        request.Headers.Add("Cookie", "should-not-forward");

        using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        BrowserRequest sent = Assert.IsType<BrowserRequest>(runtime.Request);

        Assert.Equal(_api.AbsoluteUri, sent.BaseAddress);
        Assert.Equal(new Uri(_api, "products/1").AbsoluteUri, sent.Url);
        Assert.Equal("session", sent.Session);
        Assert.Equal("request-token", sent.Antiforgery);
        Assert.Equal("\"original\"", sent.IfMatch);
        Assert.Equal("{\"name\":\"Product\"}", System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(sent.Body!)));
        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.Equal("\"version\"", response.Headers.ETag!.Tag);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
    }

    [Theory]
    [InlineData("https://untrusted.test/browser/api/main/access")]
    [InlineData("https://catalog.test/browser/api/other/access")]
    [InlineData("../other/access")]
    [InlineData("http://catalog.test/browser/api/main/access")]
    public async Task Handler_RejectsRequestsOutsideDirectory(string target)
    {
        RecordingRuntime runtime = new(new(200, "application/json", null, null));
        using HttpClient client = new(new BrowserHttpMessageHandler(runtime, _api, "session")) { BaseAddress = _api };

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(target, TestContext.Current.CancellationToken));
        Assert.Null(runtime.Request);
    }

    [Fact]
    public async Task Handler_RejectsMutationWithoutAntiforgeryAndBoundsBody()
    {
        RecordingRuntime runtime = new(new(200, "application/json", null, null));
        using BrowserHttpMessageHandler transport = new(runtime, _api, "session");
        using HttpClient client = new(transport) { BaseAddress = _api };

        await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsync("approve", null, TestContext.Current.CancellationToken));
        transport.AntiforgeryToken = "token";
        using ByteArrayContent oversized = new(new byte[BrowserHttpMessageHandler.MaximumBodyBytes + 1]);
        oversized.Headers.ContentType = new("application/json");
        await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsync("approve", oversized, TestContext.Current.CancellationToken));
        Assert.Null(runtime.Request);
    }

    [Fact]
    public async Task State_RefreshCancelsPreviousLoadAndIgnoresLateResultAfterClear()
    {
        ControlledService service = new();
        using BrowserAccessState state = new(service, "session", "main");
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        Task<HttpResult<BrowserAccessSnapshot>?> first = state.RefreshAsync(cancellationToken);
        Task<HttpResult<BrowserAccessSnapshot>?> second = state.RefreshAsync(cancellationToken);
        Assert.True(service.Requests[0].Token.IsCancellationRequested);

        service.Requests[1].Completion.SetResult(Success("session", "main", "2"));
        Assert.NotNull(await second);
        Assert.Equal("2", state.Current!.UserId);

        service.Requests[0].Completion.SetResult(Success("session", "main", "1"));
        Assert.Null(await first);
        Assert.Equal("2", state.Current!.UserId);

        Task<HttpResult<BrowserAccessSnapshot>?> third = state.RefreshAsync(cancellationToken);
        state.Clear();
        Assert.True(service.Requests[2].Token.IsCancellationRequested);
        service.Requests[2].Completion.SetResult(Success("session", "main", "1"));
        Assert.Null(await third);
        Assert.Null(state.Current);
    }

    [Fact]
    public async Task PeriodicRefresh_RetainsLastVerifiedDisplayOnlyUntilResultAndRejectsIdentityChange()
    {
        ControlledService service = new();
        using BrowserAccessState state = new(service, "session", "main");
        CancellationToken token = TestContext.Current.CancellationToken;

        Task<HttpResult<BrowserAccessSnapshot>?> initial = state.RefreshAsync(token);
        service.Requests[0].Completion.SetResult(Success("session", "main", "1"));
        await initial;

        Task<HttpResult<BrowserAccessSnapshot>?> periodic = state.RefreshAsync(token, preserveCurrent: true);
        Assert.Equal("1", state.Current!.UserId);
        service.Requests[1].Completion.SetResult(Success("session", "main", "2"));
        await periodic;
        Assert.Null(state.Current);
    }

    [Theory]
    [InlineData("other-session", "main")]
    [InlineData("session", "other-tenant")]
    public async Task State_RejectsMismatchedSessionOrTenant(string session, string tenant)
    {
        ControlledService service = new();
        using BrowserAccessState state = new(service, "session", "main");

        Task<HttpResult<BrowserAccessSnapshot>?> refresh = state.RefreshAsync(TestContext.Current.CancellationToken);
        service.Requests[0].Completion.SetResult(Success(session, tenant, "1"));
        await refresh;

        Assert.Null(state.Current);
    }

    private static HttpResult<BrowserAccessSnapshot> Success(string session, string tenant, string user)
    {
        PermissionCatalog catalog = new([]);
        BrowserAccessSnapshot access = new(session, tenant, user, "Reader", ["reader"],
            catalog.Snapshot(PermissionScope.Tenant, "revision", []), "antiforgery");
        return new(Result<BrowserAccessSnapshot>.Success(access), new(HttpStatusCode.OK));
    }

    private sealed class ControlledService : IBrowserAccessService
    {
        public List<(TaskCompletionSource<HttpResult<BrowserAccessSnapshot>> Completion, CancellationToken Token)> Requests { get; } = [];

        public Task<HttpResult<BrowserAccessSnapshot>> GetAccessAsync(CancellationToken cancellationToken)
        {
            TaskCompletionSource<HttpResult<BrowserAccessSnapshot>> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Requests.Add((completion, cancellationToken));
            return completion.Task;
        }

        public Task<HttpResult> ApproveAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HttpResult> SignOutAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static BrowserRequest ReadRequest(string identifier, object?[]? args)
    {
        Assert.Equal("craftBrowserApi.send", identifier);
        return Assert.IsType<BrowserRequest>(Assert.Single(args!));
    }

    private sealed class RecordingRuntime(BrowserResponse response) : IJSRuntime
    {
        public BrowserRequest? Request { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            Request = ReadRequest(identifier, args);
            return ValueTask.FromResult((TValue)(object)response);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Request = ReadRequest(identifier, args);
            return ValueTask.FromResult((TValue)(object)response);
        }
    }
}
