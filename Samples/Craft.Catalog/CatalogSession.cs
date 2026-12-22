using Craft.Auditing.Abstractions;
using Craft.Auditing.Configuration;
using Craft.Auditing.Persistence;
using Craft.Catalog.Client;
using Craft.Catalog.Controllers;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.Controllers;
using Craft.Data;
using Craft.MultiTenant;
using Craft.Repositories;
using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Craft.Catalog;

public sealed class CatalogSession : IAsyncDisposable
{
    #region Fields

    private readonly SqliteConnection _connection;
    private readonly IHost _host;

    #endregion

    #region Constructors

    private CatalogSession(IHost host, SqliteConnection connection, bool authenticated)
    {
        _host = host;
        _connection = connection;
        Client = host.GetTestClient();
        if (authenticated)
        {
            Client.DefaultRequestHeaders.Add("Catalog-Demo", "1");
            Client.DefaultRequestHeaders.Add("Catalog-Tenant", "main");
        }

        Products = new ProductsService(Client, new Mapper(new TypeAdapterConfig()));
    }

    #endregion

    #region Properties

    public HttpClient Client { get; }
    public IProductsService Products { get; }
    public IServiceProvider Services => _host.Services;

    #endregion

    #region Methods

    public static async Task<CatalogSession> StartAsync(bool authenticated = true, CancellationToken cancellationToken = default)
    {
        SqliteConnection connection = new("Data Source=:memory:");
        IHost? host = null;

        try
        {
            await connection.OpenAsync(cancellationToken);
            host = await new HostBuilder()
                .ConfigureLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Error))
                .ConfigureWebHost(web => web.UseTestServer()
                    .ConfigureServices(services => ConfigureServices(services, connection))
                    .Configure(app =>
                    {
                        app.UseExceptionHandler();
                        app.UseRouting();
                        app.UseAuthentication();
                        app.UseCraftMultiTenant<long>();
                        app.UseAuthorization();
                        app.UseEndpoints(endpoints =>
                        {
                            endpoints.MapControllers();
                            endpoints.MapCatalogQuotes();
                            endpoints.MapOpenApi().RequireAuthorization();
                        });
                    }))
                .StartAsync(cancellationToken);

            await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
            CatalogDbContext context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            await context.Database.MigrateAsync(cancellationToken);

            return new CatalogSession(host, connection, authenticated);
        }
        catch
        {
            host?.Dispose();
            await connection.DisposeAsync();
            throw;
        }
    }

    private static void ConfigureServices(IServiceCollection services, SqliteConnection connection)
    {
        services.AddHttpContextAccessor();
        services.AddCraftHttpTenancy<long>("catalog_tenant");
        services.AddSingleton<ITenantStore<long>>(new InMemoryTenantStore<long>(
            [new(1, "main"), new(2, "other"), new(3, "inactive", isActive: false)]));
        services.AddScoped<ITenantAccessPolicy<long>, CatalogTenantAccess>();

        services.AddScoped<IAuditContext, CatalogAuditContext>();
        services.AddCraftAuditing();
        services.AddCraftDbContext<CatalogDbContext>(options => options.UseSqlite(connection),
            features => features.UseMultiTenancy<long>().UseSoftDelete().UseConcurrency().UseAuditing());
        services.AddCraftRepositories<CatalogDbContext>(repositories => repositories.AddQuery<Product, int>(),
            options => options.MaximumPageSize = 50);

        TypeAdapterConfig mapping = new();
        mapping.NewConfig<ProductInput, Product>()
            .IgnoreNonMapped(true)
            .Map(destination => destination.Name, source => source.Name)
            .Map(destination => destination.Category, source => source.Category)
            .Map(destination => destination.PriceInCents, source => source.PriceInCents);
        mapping.NewConfig<Product, ProductDto>()
            .Map(destination => destination.ETag, source => ConcurrencyTags.Get(source));

        services.AddSingleton(mapping);
        services.AddScoped<IMapper, Mapper>();
        services.AddAuthentication("CatalogDemo").AddScheme<AuthenticationSchemeOptions, DemoAuthentication>("CatalogDemo", null);
        services.AddAuthorization();
        services.AddCraftControllers().AddApplicationPart(typeof(ProductsController).Assembly);
        services.AddOpenApi();
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        try
        {
            await _host.StopAsync();
        }
        finally
        {
            _host.Dispose();
            await _connection.DisposeAsync();
        }
    }

    #endregion
}
