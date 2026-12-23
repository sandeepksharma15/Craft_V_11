using Craft.Blazor.Components;
using Craft.Blazor.MudBlazor;
using Craft.Core.Pagination;
using Craft.Core.Results;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.HttpServices.Services;
using Craft.QuerySpec;
using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Http.Json;

namespace Craft.Blazor.Components.Tests;

public sealed class InteractionTests
{
    [Fact]
    public async Task PagerUsesServerMetadataAndDisablesBoundary()
    {
        string html = await RenderAsync<Pager>(new()
        {
            [nameof(Pager.Pagination)] = new PageInfo(1, 2, 3)
        });
        Assert.Contains("Previous</button>", html);
        Assert.Contains("disabled", html);
        Assert.Contains("1", html);
        Assert.Contains("of 3", html);
        Assert.Contains("aria-label=\"Pagination\"", html);
    }

    [Theory]
    [InlineData(ViewState.Loading, "Loading", "status")]
    [InlineData(ViewState.Empty, "No items.", "status")]
    [InlineData(ViewState.Error, "Unable to load items.", "alert")]
    public async Task ContentStateProvidesAccessibleMessage(ViewState state, string message, string role)
    {
        string html = await RenderAsync<ContentState>(new() { [nameof(ContentState.State)] = state });
        Assert.Contains(message, html);
        Assert.Contains($"role=\"{role}\"", html);
    }

    [Fact]
    public async Task GridPreservesAttributesAndExplicitStyle()
    {
        string html = await RenderAsync<Grid>(new()
        {
            [nameof(Grid.Columns)] = 2,
            [nameof(Grid.Gap)] = 8,
            ["id"] = "layout",
            ["style"] = "color:red;"
        });
        Assert.Contains("id=\"layout\"", html);
        Assert.Contains("grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;color:red;", html);
    }

    [Fact]
    public async Task QueryStateRejectsStaleResponseEvenWhenTransportIgnoresCancellation()
    {
        DelayedQuery service = new();
        using QueryPageState<string> state = new(service);
        QueryRequest first = new() { Page = 1, PageSize = 2 };
        QueryRequest next = first with { Page = 2 };
        Task old = state.LoadAsync(first);
        Task newer = state.LoadAsync(next);
        Assert.True(service.Calls[0].Token.IsCancellationRequested);
        Assert.Same(next, service.Calls[1].Query);
        service.Calls[1].Result.SetResult(Success("new", 2));
        await newer;
        service.Calls[0].Result.SetResult(Success("old"));
        await old;
        Assert.Equal(ViewState.Ready, state.State);
        Assert.Equal("new", Assert.Single(state.Page!.Items));
        Task failed = state.LoadAsync(first);
        Assert.Null(state.Page);
        service.Calls[2].Result.SetResult(new(Result<Page<string>>.Failure(new Error("denied", "Denied")), new(HttpStatusCode.Forbidden)));
        await failed;
        Assert.Equal(ViewState.Error, state.State);
        Assert.Equal(HttpStatusCode.Forbidden, state.StatusCode);
        Assert.Null(state.Page);
    }

    [Fact]
    public async Task CrudUsesOriginalStrongVersionAndPreservesConflictWithoutRetry()
    {
        RecordingHandler handler = new();
        using HttpClient http = new(handler) { BaseAddress = new Uri("https://example.test/") };
        HttpCrudService<Item, Item, Item, int> service = new(http, "items", new Mapper(new TypeAdapterConfig()));
        CrudOperations<Item, Item, Item, int> crud = new(service);
        HttpResult<VersionedItem<Item, int>> loaded = await crud.LoadAsync(5, TestContext.Current.CancellationToken);
        Assert.Equal("\"original\"", loaded.Outcome.Value.ETag);
        VersionedItem<Item, int> original = loaded.Outcome.Value;
        HttpResult<VersionedItem<Item, int>> update = await crud.UpdateAsync(original, new("new"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.PreconditionFailed, update.Response.StatusCode);
        Assert.Equal("\"original\"", handler.LastETag);
        Assert.Equal(2, handler.Calls);
        foreach (string? invalid in new string?[] { null, "*", "W/\"weak\"", "broken" })
        {
            HttpResult rejected = await crud.DeleteAsync(original with { ETag = invalid }, TestContext.Current.CancellationToken);
            Assert.True(rejected.Outcome.IsFailure);
            Assert.Null(rejected.Response.StatusCode);
        }
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task SuccessfulWritesReturnFreshVersionAndDeleteUsesIt()
    {
        RecordingHandler handler = new() { AllowWrites = true };
        using HttpClient http = new(handler) { BaseAddress = new Uri("https://example.test/") };
        HttpCrudService<Item, Item, Item, int> service = new(http, "items", new Mapper(new TypeAdapterConfig()));
        CrudOperations<Item, Item, Item, int> crud = new(service);
        HttpResult<Item> created = await crud.CreateAsync(new("first"), TestContext.Current.CancellationToken);
        Assert.True(created.Outcome.IsSuccess);
        VersionedItem<Item, int> original = (await crud.LoadAsync(5, TestContext.Current.CancellationToken)).Outcome.Value;
        HttpResult<VersionedItem<Item, int>> updated = await crud.UpdateAsync(original, new("new"), TestContext.Current.CancellationToken);
        Assert.Equal("\"original\"", handler.LastETag);
        Assert.Equal("\"fresh\"", updated.Outcome.Value.ETag);
        HttpResult deleted = await crud.DeleteAsync(updated.Outcome.Value, TestContext.Current.CancellationToken);
        Assert.True(deleted.Outcome.IsSuccess);
        Assert.Equal("\"fresh\"", handler.LastETag);
        Assert.Equal(4, handler.Calls);
    }

    [Fact]
    public async Task QueryStateExposesEmptyPageAndDoesNotInventCounts()
    {
        DelayedQuery service = new();
        using QueryPageState<string> state = new(service);
        Task load = state.LoadAsync(new() { Page = 3, PageSize = 2 });
        service.Calls[0].Result.SetResult(new(Result<Page<string>>.Success(new Page<string>([], new PageInfo(3, 2, 3))), new(HttpStatusCode.OK)));
        await load;
        Assert.Equal(ViewState.Empty, state.State);
        Assert.Equal(3, state.Page!.Pagination.TotalCount);
        Assert.True(state.Page.Pagination.HasPreviousPage);
        Assert.False(state.Page.Pagination.HasNextPage);
    }

    private static async Task<string> RenderAsync<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using HtmlRenderer renderer = new(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    private static HttpResult<Page<string>> Success(string value, long page = 1)
        => new(Result<Page<string>>.Success(new Page<string>([value], new PageInfo(page, 2, 3))), new(HttpStatusCode.OK));

    public sealed record Item(string Name);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public bool AllowWrites { get; init; }
        public int Calls { get; private set; }
        public string? LastETag { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastETag = request.Headers.IfMatch.SingleOrDefault()?.ToString();
            HttpResponseMessage response;
            if (request.Method == HttpMethod.Get)
            {
                response = new(HttpStatusCode.OK) { Content = JsonContent.Create(new Item("original")) };
                response.Headers.ETag = new("\"original\"");
            }
            else if (!AllowWrites) response = new(HttpStatusCode.PreconditionFailed);
            else if (request.Method == HttpMethod.Delete) response = new(HttpStatusCode.NoContent);
            else
            {
                response = new(HttpStatusCode.OK) { Content = JsonContent.Create(new Item("new")) };
                response.Headers.ETag = new("\"fresh\"");
            }
            return Task.FromResult(response);
        }
    }

    private sealed class DelayedQuery : IHttpQueryService<string>
    {
        public List<(QueryRequest Query, CancellationToken Token, TaskCompletionSource<HttpResult<Page<string>>> Result)> Calls { get; } = [];

        public Task<HttpResult<Page<string>>> SearchAsync(QueryRequest request, CancellationToken cancellationToken = default)
        {
            TaskCompletionSource<HttpResult<Page<string>>> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Calls.Add((request, cancellationToken, result));
            return result.Task;
        }

        public Task<HttpResult<bool>> QueryAnyAsync(QueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HttpResult<long>> QueryCountAsync(QueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
