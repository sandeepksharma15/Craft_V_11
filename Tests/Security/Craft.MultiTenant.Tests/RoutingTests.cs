using System.Diagnostics.CodeAnalysis;
using Craft.Core.Abstractions;
using Craft.Data;
using Craft.Domain.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.MultiTenant.Tests;

public sealed class RoutingTests
{
    [Fact]
    public async Task DatabaseRouting_UsesEstablishedScopeAndDoesNotFallBack()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using SqliteConnection first = new("Data Source=:memory:");
        await using SqliteConnection second = new("Data Source=:memory:");
        await first.OpenAsync(token);
        await second.OpenAsync(token);
        Dictionary<long, SqliteConnection> databases = new() { [1] = first, [2] = second };

        ServiceCollection services = new();
        services.AddCraftMultiTenant<long>();
        int routed = 0;
        services.AddCraftTenantDbContext<RoutedContext, long>((_, tenantId, options) =>
        {
            routed++;
            options.UseSqlite(databases[tenantId]);
        }, features => features.UseSoftDelete());

        await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        await using (AsyncServiceScope missing = provider.CreateAsyncScope())
        {
            Assert.Throws<InvalidOperationException>(() => missing.ServiceProvider.GetRequiredService<RoutedContext>());
            Assert.Equal(0, routed);
        }

        await using (AsyncServiceScope scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "first"));
            RoutedContext context = scope.ServiceProvider.GetRequiredService<RoutedContext>();
            await context.Database.EnsureCreatedAsync(token);
            context.Rows.Add(new TenantRow { Name = "first" });
            await context.SaveChangesAsync(token);
            Assert.Same(first, context.Database.GetDbConnection());
        }

        await using (AsyncServiceScope scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(2, "second"));
            RoutedContext context = scope.ServiceProvider.GetRequiredService<RoutedContext>();
            await context.Database.EnsureCreatedAsync(token);
            Assert.Empty(await context.Rows.ToListAsync(token));
            context.Rows.Add(new TenantRow { Name = "second" });
            await context.SaveChangesAsync(token);
            Assert.Same(second, context.Database.GetDbConnection());
            Assert.Equal("second", (await context.Rows.SingleAsync(token)).Name);
        }

        await using (AsyncServiceScope scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "first"));
            RoutedContext context = scope.ServiceProvider.GetRequiredService<RoutedContext>();
            Assert.Equal("first", (await context.Rows.SingleAsync(token)).Name);
        }

        Assert.Equal(3, routed);
    }

    [Fact]
    public void Registration_ValidatesArgumentsAndSupportsDefaultKey()
    {
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddCraftTenantDbContext<RoutedContext, long>((_, _, _) => { }, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddCraftTenantDbContext<RoutedContext, long>(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddCraftTenantDbContext<RoutedContext, long>((_, _, _) => { }, null!));
        ServiceCollection services = new();
        Assert.Same(services, services.AddCraftTenantDbContext<RoutedContext>((_, _, _) => { }, _ => { }));
    }

    [Fact]
    public void DatabaseRouting_RejectsInconsistentCustomContext()
    {
        Reject(new InvalidTenant<long>(false, 1));
        Reject(new InvalidTenant<long>(true, 0));
        Reject(new InvalidTenant<string>(true, " "));
    }

    private static void Reject<TKey>(ICurrentTenant<TKey> tenant) where TKey : notnull
    {
        ServiceCollection services = new();
        services.AddScoped<ICurrentTenant<TKey>>(_ => tenant);
        services.AddCraftTenantDbContext<RoutedContext, TKey>((_, _, _) =>
            throw new InvalidOperationException("Provider must not be called."), _ => { });
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<RoutedContext>());
        Assert.Contains("established tenant", exception.Message);
    }

    private sealed class InvalidTenant<TKey>(bool found, TKey key) : ICurrentTenant<TKey> where TKey : notnull
    {
        public string Identifier => "invalid";
        public bool IsAvailable => true;

        public bool TryGetId([MaybeNullWhen(false)] out TKey id)
        {
            id = key;
            return found;
        }
    }

    private sealed class RoutedContext(DbContextOptions<RoutedContext> options) : CraftDbContext(options)
    {
        public DbSet<TenantRow> Rows => Set<TenantRow>();
    }

    private sealed class TenantRow : IHasTenant<long>, ISoftDelete
    {
        public int Id { get; set; }
        public long TenantId { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsDeleted { get; set; }
    }
}
