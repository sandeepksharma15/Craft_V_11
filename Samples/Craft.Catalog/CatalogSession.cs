using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Craft.Identity.Models;
using Craft.Permissions;
using Craft.Catalog.Security;
using Craft.Catalog.Browser;
using Craft.IdentityEF.Security;
using Craft.Auditing.Abstractions;
using Craft.Auditing.Configuration;
using Craft.Auditing.Persistence;
using Craft.Catalog.Client;
using Craft.Configuration;
using Craft.Core.Results;
using Microsoft.Extensions.Configuration;
using Craft.Catalog.Controllers;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.Catalog.Jobs;
using Craft.Jobs;
using Craft.Catalog.Emails;
using Craft.Emails;
using Craft.Notifications;
using Craft.Controllers;
using Craft.Data;
using Craft.MultiTenant;
using Craft.Outbox;
using Craft.Repositories;
using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace Craft.Catalog;

public sealed class CatalogSession : IAsyncDisposable
{
    #region Fields

    private readonly SqliteConnection _connection;
    private readonly SqliteConnection _securityConnection;
    private readonly IHost _host;
    private readonly string _fileRoot;

    #endregion

    #region Constructors

    private CatalogSession(IHost host, SqliteConnection connection, SqliteConnection securityConnection, string fileRoot, bool authenticated, Uri? browserOrigin = null)
    {
        _host = host;
        _fileRoot = fileRoot;
        _connection = connection;
        _securityConnection = securityConnection;
        Client = browserOrigin is null ? host.GetTestClient() : new HttpClient { BaseAddress = browserOrigin };
        if (authenticated && browserOrigin is null)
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

    internal Task WaitForShutdownAsync() => _host.WaitForShutdownAsync();

    #endregion

    #region Methods

    public static Task<CatalogSession> StartAsync(bool authenticated = true, CancellationToken cancellationToken = default)
        => StartAsync(null, authenticated, cancellationToken);

    public static Task<CatalogSession> StartAsync(Action<LoggerConfiguration>? configureLogging, bool authenticated = true,
        CancellationToken cancellationToken = default)
        => StartCoreAsync(configureLogging, authenticated, null, null, cancellationToken);

    internal static Task<CatalogSession> StartBrowserVerificationAsync(string password, X509Certificate2 certificate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (string.IsNullOrWhiteSpace(password) || password.Length < 16)
            throw new ArgumentException("Supply a fresh test password of at least 16 characters.", nameof(password));

        return StartCoreAsync(null, false, password, certificate, cancellationToken);
    }

    private static async Task<CatalogSession> StartCoreAsync(Action<LoggerConfiguration>? configureLogging, bool authenticated,
        string? browserPassword, X509Certificate2? certificate, CancellationToken cancellationToken)
    {
        SqliteConnection connection = new("Data Source=:memory:");
        SqliteConnection securityConnection = new($"Data Source=catalog-security-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
        IHost? host = null;
        string fileRoot = Path.Combine(Path.GetTempPath(), "craft-catalog-files-" + Guid.NewGuid().ToString("N"));

        try
        {
            await connection.OpenAsync(cancellationToken);
            await securityConnection.OpenAsync(cancellationToken);
            host = await new HostBuilder()
                .ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Catalog:Repository:MaximumPageSize"] = "50",
                        ["Serilog:MinimumLevel:Default"] = "Error",
                        ["Serilog:MinimumLevel:Override:Microsoft"] = "Error",
                        ["Serilog:MinimumLevel:Override:System"] = "Error",
                        ["Serilog:Using:0"] = "Serilog.Sinks.Console",
                        ["Serilog:WriteTo:0:Name"] = "Console",
                        ["Serilog:WriteTo:0:Args:restrictedToMinimumLevel"] = "Error"
                    }))
                .ConfigureServices((context, services) => services.AddCraftSerilog(context.Configuration, configureLogging))
                .ConfigureWebHost(web =>
                {
                    web.UseSetting(WebHostDefaults.ApplicationKey, typeof(CatalogSession).Assembly.GetName().Name!);
                    web.UseContentRoot(AppContext.BaseDirectory);
                    web.UseStaticWebAssets();
                    if (certificate is null)
                        web.UseTestServer();
                    else
                        web.UseKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));

                    web.ConfigureServices((context, services) =>
                        ConfigureServices(services, context.Configuration, connection, securityConnection.ConnectionString, fileRoot,
                            browserVerification: certificate is not null))
                    .Configure(app =>
                    {
                        app.UseCraftRequestLogging();
                        app.UseExceptionHandler();
                        app.UseRouting();
                        app.Use(async (context, next) =>
                        {
                            if (context.Request.Path.StartsWithSegments("/browser"))
                                context.Response.Headers.CacheControl = "no-store";
                            await next(context);
                        });
                        app.UseRateLimiter();
                        app.UseAuthentication();
                        app.UseCraftMultiTenant<long>();
                        app.UseAuthorization();
                        app.Use(CatalogBrowserSession.GuardBrowserApiAsync);
                        app.UseAntiforgery();
                        app.UseEndpoints(endpoints =>
                        {
                            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "Craft.Catalog.staticwebassets.endpoints.json")))
                                endpoints.MapStaticAssets("Craft.Catalog.staticwebassets.endpoints.json");
                            endpoints.MapControllers();
                            endpoints.MapCatalogBrowser();
                            endpoints.MapCraftSecurityEndpoints();
                            endpoints.MapCatalogPermissions();
                            endpoints.MapCatalogQuotes();
                            endpoints.MapCatalogFiles();
                            endpoints.MapCatalogNotifications();
                            endpoints.MapOpenApi().RequireAuthorization();
                        });
                    });
                })
                .StartAsync(cancellationToken);

            await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
            CatalogDbContext context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            await context.Database.MigrateAsync(cancellationToken);
            await SeedSecurityAsync(scope.ServiceProvider, cancellationToken, browserPassword);
            if (browserPassword is not null)
                await SeedBrowserNotificationsAsync(host.Services, cancellationToken);

            Uri? origin = null;
            if (certificate is not null)
            {
                IServerAddressesFeature addresses = host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()
                    ?? throw new InvalidOperationException("Missing browser verification address.");
                origin = new Uri(addresses.Addresses.Single());
                if (!origin.IsLoopback || origin.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidOperationException("The verification host must be HTTPS loopback only.");
            }

            return new CatalogSession(host, connection, securityConnection, fileRoot, authenticated, origin);
        }
        catch
        {
            host?.Dispose();
            await connection.DisposeAsync();
            await securityConnection.DisposeAsync();
            if (Directory.Exists(fileRoot))
                Directory.Delete(fileRoot, recursive: true);
            throw;
        }
    }

    private static void ConfigureServices(IServiceCollection services, IConfiguration configuration, SqliteConnection connection, string securityConnection, string fileRoot, bool browserVerification)
    {
        services.AddHttpContextAccessor();
        services.AddCraftRequestLogging();
        services.AddCatalogBrowser();
        services.AddCraftHttpTenancy<long>("catalog_tenant");
        services.AddCraftMemoryCache("reference-catalog").AddCraftTenantCache<long>();
        services.AddCraftTenantLocalFiles<long>(fileRoot, options => options.UploadTypes.Add("documents",
            new() { MaximumBytes = 1024 * 1024, AllowedExtensions = [".txt", ".pdf"] }));
        services.AddCraftIdentitySecurity<CatalogSecurityContext, CraftUser<long>, CraftRole<long>, long, long>(
            options => options.UseSqlite(securityConnection).UseCraftPermissionStorage<long, long>(), options =>
            {
                options.Issuer = "catalog-test";
                options.Audience = "catalog-api";
                options.ActiveKeyId = "ephemeral";
                options.SigningKeys = new() { ["ephemeral"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };
            }, options => options.TenantClaimType = "catalog_tenant");

        services.AddCraftPermissions<CatalogSecurityContext, long, long>(CatalogAuthorization.Catalog)
            .AddCraftPermissionAuthorization();

        services.AddScoped<IAuditContext, CatalogAuditContext>();
        services.AddCraftAuditing();
        services.AddCraftDbContext<CatalogDbContext>(options => options.UseSqlite(connection),
            features => features.UseMultiTenancy<long>().UseSoftDelete().UseConcurrency().UseAuditing().UseTenantOutbox<long>().UseTenantNotifications<long>());
        services.AddSingleton<CatalogEmailCapture>();
        services.AddCraftEmails<CatalogEmailProvider>();
        services.AddCraftNotifications<long>(channels => channels.AddInApp<CatalogDbContext, long>().AddEmail());
        services.AddCraftNotificationStorage<CatalogDbContext, long>();
        services.AddScoped<INotificationEmailRecipient<long>, CatalogNotificationRecipient>();
        services.AddCraftTenantJobs<CatalogDbContext, long, CatalogOutboxPublisher>(jobs => jobs
            .Add<InvalidateQuoteJob, InvalidateQuoteArguments>("catalog.quote.invalidate.v1")
            .AddEmailDelivery().AddNotificationDelivery<CatalogDbContext, long>());
        services.AddCraftEmailQueue<CatalogDbContext>();
        services.AddCraftNotificationQueue<CatalogDbContext, long>();
        services.AddCraftTenantJobWorker<CatalogDbContext, long, CatalogJobTenantSource>(runHosted: false);
        services.AddCraftOptions<RepositoryOptions>(configuration, "Catalog:Repository");
        services.AddCraftRepositories<CatalogDbContext>(repositories => repositories.AddQuery<Product, int>());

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
        AuthenticationBuilder authentication = services.AddAuthentication("CatalogTest")
            .AddPolicyScheme("CatalogTest", null, options => options.ForwardDefaultSelector = context =>
                (context.Request.Path.StartsWithSegments("/browser") || context.Request.Path.StartsWithSegments("/_blazor"))
                    ? IdentityConstants.ApplicationScheme
                    : browserVerification || context.Request.Headers.ContainsKey("Authorization")
                        ? Craft.Authentication.ServiceCollectionExtensions.Scheme : "CatalogDemo");

        if (!browserVerification)
            authentication.AddScheme<AuthenticationSchemeOptions, DemoAuthentication>("CatalogDemo", null);
        services.AddAuthorization();
        services.AddCraftControllers().AddApplicationPart(typeof(ProductsController).Assembly);
        services.AddOpenApi();
    }

    private static async Task SeedSecurityAsync(IServiceProvider services, CancellationToken cancellationToken, string? browserPassword)
    {
        CatalogSecurityContext context = services.GetRequiredService<CatalogSecurityContext>();
        await context.Database.MigrateAsync(cancellationToken);
        UserManager<CraftUser<long>> users = services.GetRequiredService<UserManager<CraftUser<long>>>();
        CraftUser<long> firstAccount = new() { UserName = "catalog-demo" };
        CraftUser<long> secondAccount = new() { UserName = "catalog-demo-other" };
        IdentityResult first = browserPassword is null ? await users.CreateAsync(firstAccount) : await users.CreateAsync(firstAccount, browserPassword);
        IdentityResult second = browserPassword is null ? await users.CreateAsync(secondAccount) : await users.CreateAsync(secondAccount, browserPassword);
        if (!first.Succeeded || !second.Succeeded)
            throw new InvalidOperationException("Unable to create sample accounts.");

        CraftUser<long>? viewer = null;
        if (browserPassword is not null)
        {
            viewer = new() { UserName = "catalog-tenant-member" };
            if (!(await users.CreateAsync(viewer, browserPassword)).Succeeded)
                throw new InvalidOperationException("Unable to create browser verification member.");

            RoleManager<CraftRole<long>> roles = services.GetRequiredService<RoleManager<CraftRole<long>>>();
            if (!(await roles.CreateAsync(new() { Name = "catalog-reader" })).Succeeded
                || !(await users.AddToRoleAsync(firstAccount, "catalog-reader")).Succeeded)
                throw new InvalidOperationException("Unable to configure the browser verification role.");
        }

        context.Tenants.AddRange(new() { Id = 1, Identifier = "main" }, new() { Id = 2, Identifier = "other" },
            new() { Id = 3, Identifier = "inactive", IsActive = false });
        context.Memberships.AddRange(new() { UserId = 1, TenantId = 1 }, new() { UserId = 2, TenantId = 2 });
        if (viewer is not null)
            context.Memberships.Add(new() { UserId = viewer.Id, TenantId = 1 });

        await context.SaveChangesAsync(cancellationToken);

        IPermissionProvisioner<long, long> provisioner = services.GetRequiredService<IPermissionProvisioner<long, long>>();
        PermissionCatalogPlan plan = await provisioner.PlanAsync(cancellationToken);
        if (!(await provisioner.ApplyAsync(plan, cancellationToken)).IsSuccess
            || !(await provisioner.AssignTenantRoleAsync(1, 1, "catalog.admin", cancellationToken)).IsSuccess
            || !(await provisioner.AssignTenantRoleAsync(1, 1, "catalog.operator", cancellationToken)).IsSuccess
            || !(await provisioner.AssignTenantRoleAsync(2, 2, "catalog.operator", cancellationToken)).IsSuccess)
            throw new InvalidOperationException("Unable to provision sample permissions.");

        if (viewer is not null && !(await provisioner.AssignTenantRoleAsync(viewer.Id, 1, "catalog.viewer", cancellationToken)).IsSuccess)
            throw new InvalidOperationException("Unable to provision browser verification member.");
    }

    private static async Task SeedBrowserNotificationsAsync(IServiceProvider services, CancellationToken token)
    {
        await using (AsyncServiceScope scope = services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
            INotificationQueue<CatalogDbContext, long> queue = scope.ServiceProvider.GetRequiredService<INotificationQueue<CatalogDbContext, long>>();
            for (int index = 1; index <= 2; index++)
            {
                Result<Guid> result = queue.Queue(new(1, "catalog.browser", $"Catalog notice {index}", "Browser verification notice."));
                if (result.IsFailure)
                    throw new InvalidOperationException("Unable to queue browser verification notice.");
            }

            await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().SaveChangesAsync(token);
        }

        await services.GetRequiredService<IJobWorker<CatalogDbContext>>().RunOnceAsync(token);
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
            await _securityConnection.DisposeAsync();
            if (Directory.Exists(_fileRoot))
                Directory.Delete(_fileRoot, recursive: true);
        }
    }

    #endregion
}
