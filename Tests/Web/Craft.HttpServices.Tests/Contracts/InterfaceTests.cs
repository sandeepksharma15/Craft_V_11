using System.Net;
using System.Text.Json;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.HttpServices.Services;
using Craft.QuerySpec;
using Mapster;
using MapsterMapper;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.HttpServices.Tests.Contracts;

public sealed class InterfaceTests
{
    private sealed class ResponseHandler : HttpMessageHandler
    {
        #region Protected Methods

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string payload = request.RequestUri!.AbsolutePath.EndsWith("/count", StringComparison.Ordinal)
                ? "2" : JsonSerializer.Serialize(request.RequestUri.PathAndQuery);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload)
            });
        }

        #endregion Protected Methods
    }

    [Fact]
    public async Task TypedClient_ResolvesInterfaceAndUsesConfiguredEndpoint()
    {
        ServiceCollection services = new();
        _ = services.AddSingleton(new TypeAdapterConfig());
        _ = services.AddScoped<IMapper, Mapper>();
        _ = services.AddHttpClient<ICustomers, Customers>(client =>
            client.BaseAddress = new Uri("https://example.test/"))
            .ConfigurePrimaryHttpMessageHandler(() => new ResponseHandler());
        await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        ICustomers client = scope.ServiceProvider.GetRequiredService<ICustomers>();

        HttpResult<string> result = await client.GetAsync(7, cancellationToken: TestContext.Current.CancellationToken);
        HttpResult<long> count = await client.QueryCountAsync(new QueryRequest(), TestContext.Current.CancellationToken);

        Assert.Equal("/api/customers/items/7?includeDetails=false", result.Outcome.Value);
        Assert.Equal(2, count.Outcome.Value);
        _ = Assert.IsType<IHttpCrudService<string, Input, Input, int>>(client, exactMatch: false);
        _ = Assert.IsType<IHttpReadService<string, int>>(client, exactMatch: false);
        _ = Assert.IsType<IHttpQueryService<string>>(client, exactMatch: false);
    }

    [Fact]
    public void DefaultKeyClients_ImplementCompleteInterfaceHierarchy()
    {
        using HttpClient client = new();
        IMapper mapper = new Mapper(new TypeAdapterConfig());
        IHttpReadService<string> read = new HttpReadService<string>(client, "items", mapper);
        IHttpCrudService<string, Input, Input> crud = new HttpCrudService<string, Input, Input>(client, "items", mapper);
        IHttpSoftDeleteService<string, Input, Input> soft = new HttpSoftDeleteService<string, Input, Input>(client, "items", mapper);
        IHttpQueryReadService<string> queryRead = new HttpQueryReadService<string>(client, "items", mapper);
        IHttpQueryService<string, Input, Input> query = new HttpQueryService<string, Input, Input>(client, "items", mapper);
        IHttpQuerySoftDeleteService<string, Input, Input> querySoft = new HttpQuerySoftDeleteService<string, Input, Input>(client, "items", mapper);

        _ = Assert.IsType<IHttpReadService<string, KeyType>>(read, exactMatch: false);
        _ = Assert.IsType<IHttpReadService<string>>(crud, exactMatch: false);
        _ = Assert.IsType<IHttpCrudService<string, Input, Input>>(soft, exactMatch: false);
        _ = Assert.IsType<IHttpReadService<string>>(queryRead, exactMatch: false);
        _ = Assert.IsType<IHttpCrudService<string, Input, Input>>(query, exactMatch: false);
        _ = Assert.IsType<IHttpSoftDeleteService<string, Input, Input>>(querySoft, exactMatch: false);
    }

    public sealed record Input(string Name);

    public interface ICustomers : IHttpQuerySoftDeleteService<string, Input, Input, int>;

    public sealed class Customers(HttpClient client, IMapper mapper)
        : HttpQuerySoftDeleteService<string, Input, Input, int>(client, "api/customers", mapper), ICustomers;
}
