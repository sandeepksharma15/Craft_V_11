using System.Security.Claims;
using Craft.Core.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.MultiTenant.Tests;

public sealed class ScopeTests
{
    [Fact]
    public void Context_IsUnavailableUntilEstablishedAndCannotBeRebound()
    {
        ServiceCollection services = new();
        services.AddCraftMultiTenant<long>().AddCraftMultiTenant<long>();
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();

        ICurrentTenant<long> current = first.ServiceProvider.GetRequiredService<ICurrentTenant<long>>();
        ITenantContextInitializer<long> initializer = first.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>();
        Assert.Same(current, initializer);
        Assert.False(current.IsAvailable);
        Assert.Null(current.Identifier);
        Assert.False(current.TryGetId(out _));

        Assert.Throws<ArgumentNullException>(() => initializer.Establish(null!));
        Assert.Throws<InvalidOperationException>(() => initializer.Establish(new(2, "disabled", false)));
        initializer.Establish(new(1, "main"));

        Assert.True(current.IsAvailable);
        Assert.True(current.TryGetId(out long id));
        Assert.Equal(1, id);
        Assert.Equal("main", current.Identifier);
        Assert.Throws<InvalidOperationException>(() => initializer.Establish(new(2, "other")));

        ICurrentTenant<long> other = second.ServiceProvider.GetRequiredService<ICurrentTenant<long>>();
        Assert.False(other.TryGetId(out _));
        second.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(2, "other"));
        Assert.True(other.TryGetId(out long otherId));
        Assert.Equal(2, otherId);
        Assert.Equal("main", current.Identifier);
    }

    [Fact]
    public void DefaultKeyRegistration_SharesSameScopeAndRejectsMixedRegistration()
    {
        ServiceCollection services = new();
        services.AddCraftMultiTenant();
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        ICurrentTenant alias = scope.ServiceProvider.GetRequiredService<ICurrentTenant>();
        ICurrentTenant<KeyType> generic = scope.ServiceProvider.GetRequiredService<ICurrentTenant<KeyType>>();

        Assert.False(alias.TryGetId(out _));
        Assert.False(alias.IsAvailable);
        Assert.Equal(generic.Identifier, alias.Identifier);
        KeyType key = 1;
        scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<KeyType>>().Establish(new(key, "default"));
        Assert.True(alias.IsAvailable);
        Assert.True(alias.TryGetId(out KeyType actual));
        Assert.Equal(key, actual);
        Assert.Equal("default", alias.Identifier);
        IApplicationBuilder app = new ApplicationBuilder(provider);
        Assert.Same(app, app.UseCraftMultiTenant());
        Assert.Throws<ArgumentNullException>(() => ((IEndpointConventionBuilder)null!).RequireTenant());

        ServiceCollection conflicting = new();
        conflicting.AddScoped<ICurrentTenant<long>>(_ => null!);
        Assert.Throws<InvalidOperationException>(() => conflicting.AddCraftMultiTenant<long>());
    }

    [Fact]
    public void Registration_RejectsConflictingHttpClaimsAndInvalidArguments()
    {
        ServiceCollection services = new();
        Assert.Same(services, services.AddCraftHttpTenancy("tenant"));
        Assert.Same(services, services.AddCraftHttpTenancy("tenant"));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftHttpTenancy<int>("tenant"));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftHttpTenancy("different"));

        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddCraftHttpTenancy<long>("tenant"));
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddCraftMultiTenant<long>());
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddCraftHttpTenancy<long>(" "));
        Assert.Throws<ArgumentException>(() => new ClaimTenantIdentifierSource(""));
        Assert.Throws<ArgumentNullException>(() => new ClaimTenantIdentifierSource("tenant").GetIdentifier(null!));
    }

    [Fact]
    public async Task Directory_RejectsInvalidKeysDuplicatesAndUntrustedCaseAliases()
    {
        Assert.Throws<ArgumentException>(() => new TenantInfo<long>(0, "invalid"));
        Assert.Throws<ArgumentNullException>(() => new TenantInfo<string>(null!, "invalid"));
        Assert.Throws<ArgumentNullException>(() => new InMemoryTenantStore<long>(null!));
        Assert.Throws<ArgumentNullException>(() => new InMemoryTenantStore<long>([null!]));
        Assert.Throws<ArgumentException>(() => new TenantInfo<string>(" ", "invalid"));
        Assert.Equal("valid", new TenantInfo<string>("valid", "a").Id);
        Assert.Throws<ArgumentException>(() => new TenantInfo<long>(1, " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TenantInfo<long>(1, new string('x', 257)));
        Assert.Throws<ArgumentException>(() => new InMemoryTenantStore<long>([new(1, "a"), new(2, "a")]));
        Assert.Throws<ArgumentException>(() => new InMemoryTenantStore<long>([new(1, "a"), new(1, "b")]));

        CancellationToken token = TestContext.Current.CancellationToken;
        InMemoryTenantStore<long> store = new([new(1, "a"), new(2, "b", false)]);
        Assert.Equal(1, (await store.FindAsync("a", token))!.Id);
        Assert.False((await store.FindAsync("b", token))!.IsActive);
        Assert.Null(await store.FindAsync("A", token));
        Assert.Null(await store.FindAsync("unknown", token));
        Assert.Throws<OperationCanceledException>(() => store.FindAsync("a", new CancellationToken(true)));
    }

    [Fact]
    public void Claims_UseOnlyOneClaimFromAuthenticatedIdentities()
    {
        ClaimTenantIdentifierSource source = new("tenant");
        DefaultHttpContext context = new();
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant", "spoofed")]));
        Assert.Null(source.GetIdentifier(context));

        ClaimsIdentity identity = new([new Claim("tenant", "main")], "verified");
        context.User.AddIdentity(identity);
        Assert.Equal("main", source.GetIdentifier(context));

        identity.AddClaim(new Claim("tenant", "other"));
        Assert.Null(source.GetIdentifier(context));
    }
}
