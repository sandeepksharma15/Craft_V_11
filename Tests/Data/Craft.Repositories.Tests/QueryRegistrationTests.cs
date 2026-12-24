using Microsoft.Extensions.DependencyInjection;

namespace Craft.Repositories.Tests;

public sealed class QueryRegistrationTests
{
    [Fact]
    public void QueryRegistration_ResolvesOneRepositoryPerScopeAcrossInterfaces()
    {
        using Fixture fixture = new();
        ServiceCollection services = new();
        services.AddScoped(_ => fixture.Open());
        services.AddCraftRepositories<ShopContext>(builder => builder.AddQuery<Product, int>().AddQuery<Note>());
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        IQueryReadRepository<Product, int> products = scope.ServiceProvider.GetRequiredService<IQueryReadRepository<Product, int>>();
        IQueryReadRepository<Note> notes = scope.ServiceProvider.GetRequiredService<IQueryReadRepository<Note>>();

        Assert.Same(products, scope.ServiceProvider.GetRequiredService<IRepository<Product, int>>());
        Assert.Same(products, scope.ServiceProvider.GetRequiredService<IQueryRepository<Product, int>>());
        Assert.Same(notes, scope.ServiceProvider.GetRequiredService<IQueryRepository<Note>>());
        Assert.Same(notes, scope.ServiceProvider.GetRequiredService<IQueryRepository<Note, KeyType>>());
        Assert.Same(notes, scope.ServiceProvider.GetRequiredService<IQueryReadRepository<Note, KeyType>>());
        Assert.Same(notes, scope.ServiceProvider.GetRequiredService<IRepository<Note>>());
        Assert.Same(notes, scope.ServiceProvider.GetRequiredService<IReadRepository<Note>>());
        Assert.Throws<InvalidOperationException>(() =>
            services.AddCraftRepositories<ShopContext>(builder => builder.AddQuery<Product, int>()));
    }
}
