using System.Net;
using System.Text;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.HttpServices.Services;
using Mapster;
using MapsterMapper;

namespace Craft.HttpServices.Tests.Contracts;

public sealed class ContractTests
{
    #region Private Methods

    private static IMapper CreateMapper() => new Mapper(new TypeAdapterConfig());

    #endregion Private Methods

    #region Private Classes

    private sealed class CaptureHandler : HttpMessageHandler
    {
        #region Protected Methods

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(request.RequestUri!.AbsoluteUri), Encoding.UTF8, "application/json")
            });

        #endregion Protected Methods
    }

    private sealed class NullKey
    {
        #region Public Methods

        public override string ToString() => null!;

        #endregion Public Methods
    }

    #endregion Private Classes

    #region Public Methods

    [Fact]
    public async Task BatchModels_RejectDuplicateIdsAndNullValuesBeforeSending()
    {
        using HttpClient client = new();
        IHttpSoftDeleteService<string, Input, Input, string> service =
            new HttpSoftDeleteService<string, Input, Input, string>(client, "items", CreateMapper());
        CancellationToken token = TestContext.Current.CancellationToken;

        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteBatchAsync([new("a"), new("a")], token));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.RestoreBatchAsync([new("a"), new("a")], token));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateBatchAsync([new("a", new("one")), new("a", new("two"))], token));
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => service.DeleteBatchAsync([new(null!)], token));
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => service.UpdateBatchAsync([new("a", null!)], token));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("W/\"weak\"")]
    [InlineData("unquoted")]
    [InlineData("\"first\", \"second\"")]
    public async Task BatchPreconditions_RejectInvalidTokensBeforeSending(string tag)
    {
        using HttpClient client = new();
        IHttpSoftDeleteService<string, Input, Input, int> service =
            new HttpSoftDeleteService<string, Input, Input, int>(client, "items", CreateMapper());
        CancellationToken token = TestContext.Current.CancellationToken;

        Exception? update = await Record.ExceptionAsync(() => service.UpdateBatchAsync([new(1, new Input("name"), tag)], token));
        Exception? delete = await Record.ExceptionAsync(() => service.DeleteBatchAsync([new(1, tag)], token));
        Exception? restore = await Record.ExceptionAsync(() => service.RestoreBatchAsync([new(1, tag)], token));

        Assert.True(update is ArgumentException or FormatException);
        Assert.True(delete is ArgumentException or FormatException);
        Assert.True(restore is ArgumentException or FormatException);
    }

    [Fact]
    public void Constructors_SupportDefaultKeysAndValidateDependencies()
    {
        using HttpClient client = new();
        IMapper mapper = CreateMapper();
        Assert.NotNull(new HttpReadService<string>(client, "api/items", mapper));
        Assert.NotNull(new HttpCrudService<string, Input, Input>(client, "api/items", mapper));
        Assert.NotNull(new HttpSoftDeleteService<string, Input, Input>(client, "api/items", mapper));
        _ = Assert.Throws<ArgumentNullException>(() => new HttpReadService<string>(client, "api/items", null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/api/items")]
    [InlineData("api/")]
    [InlineData("api/./items")]
    [InlineData("api/../items")]
    [InlineData("api?q=1")]
    [InlineData("https://example.test")]
    [InlineData("api/%2f")]
    public void EndpointValidation_PreventsAmbiguousOrExternalRoutes(string endpoint)
    {
        using HttpClient client = new();
        _ = Assert.ThrowsAny<ArgumentException>(() => new HttpReadService<string>(client, endpoint, CreateMapper()));
    }

    [Fact]
    public async Task Guards_RejectInvalidArgumentsWithoutSending()
    {
        using HttpClient client = new();
        HttpSoftDeleteService<string, Input, Input, string> service = new(client, "api/items", CreateMapper());
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => service.GetAsync(null!, cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.GetAsync("", cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.GetAsync(".", cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.GetAsync("..", cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.GetAsync("a/b", cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.GetAsync("a\\b", cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetPageAsync(0, cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetPageAsync(1, 0, cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => service.CreateAsync(null!, cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => service.UpdateAsync("1", null!, cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => service.CreateBatchAsync(null!, cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.CreateBatchAsync([], cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.CreateBatchAsync([null!], cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateBatchAsync([], cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteBatchAsync([], cancellationToken: TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.RestoreBatchAsync([], cancellationToken: TestContext.Current.CancellationToken));
        HttpReadService<string, NullKey> nullKey = new(client, "api/items", CreateMapper());
        _ = await Assert.ThrowsAsync<ArgumentException>(() => nullKey.GetAsync(new NullKey(), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Keys_AreFormattedInvariantlyAndEscapedAsSingleSegments()
    {
        using HttpClient client = new(new CaptureHandler()) { BaseAddress = new Uri("https://example.test/prefix/") };
        HttpReadService<string, string> service = new(client, "api/my-items_2", CreateMapper());
        HttpResult<string> result = await service.GetAsync("a ?#%", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("https://example.test/prefix/api/my-items_2/items/a%20%3F%23%25?includeDetails=false", result.Outcome.Value);

        HttpReadService<string, decimal> numeric = new(client, "api/items", CreateMapper());
        HttpResult<string> number = await numeric.GetAsync(1.25m, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("/1.25?", number.Outcome.Value);
    }

    #endregion Public Methods

    public sealed record Input(string Name);
}
