using System.Net;
using System.Text.Json;
using Craft.QuerySpec;
using Mapster;
using MapsterMapper;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.HttpServices.Tests;

public sealed class InterfaceTests
{
    [Fact]
    public async Task TypedClient_ResolvesInterfaceAndUsesConfiguredEndpoint()
    {
        ServiceCollection services = new();
        services.AddSingleton(new TypeAdapterConfig());
        services.AddScoped<IMapper, Mapper>();
        services.AddHttpClient<ICustomers, Customers>(client =>
            client.BaseAddress = new Uri("https://example.test/"))
            .ConfigurePrimaryHttpMessageHandler(() => new ResponseHandler());
        await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        ICustomers client = scope.ServiceProvider.GetRequiredService<ICustomers>();

        HttpResult<string> result = await client.GetAsync(7, cancellationToken: TestContext.Current.CancellationToken);
        HttpResult<long> count = await client.QueryCountAsync(new QueryRequest(), TestContext.Current.CancellationToken);

        Assert.Equal("/api/customers/items/7?includeDetails=false", result.Outcome.Value);
        Assert.Equal(2, count.Outcome.Value);
        Assert.IsAssignableFrom<IHttpCrudService<string, Input, Input, int>>(client);
        Assert.IsAssignableFrom<IHttpReadService<string, int>>(client);
        Assert.IsAssignableFrom<IHttpQueryService<string>>(client);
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

        Assert.IsAssignableFrom<IHttpReadService<string, KeyType>>(read);
        Assert.IsAssignableFrom<IHttpReadService<string>>(crud);
        Assert.IsAssignableFrom<IHttpCrudService<string, Input, Input>>(soft);
        Assert.IsAssignableFrom<IHttpReadService<string>>(queryRead);
        Assert.IsAssignableFrom<IHttpCrudService<string, Input, Input>>(query);
        Assert.IsAssignableFrom<IHttpSoftDeleteService<string, Input, Input>>(querySoft);
    }

    public sealed record Input(string Name);

    public interface ICustomers : IHttpQuerySoftDeleteService<string, Input, Input, int>;

    public sealed class Customers(HttpClient client, IMapper mapper)
        : HttpQuerySoftDeleteService<string, Input, Input, int>(client, "api/customers", mapper), ICustomers;

    private sealed class ResponseHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string payload = request.RequestUri!.AbsolutePath.EndsWith("/count", StringComparison.Ordinal)
                ? "2" : JsonSerializer.Serialize(request.RequestUri.PathAndQuery);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload)
            });
        }
    }
}
