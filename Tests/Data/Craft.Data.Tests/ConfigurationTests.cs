using Craft.Core.Abstractions;
using Craft.Domain.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Data.Tests;

public class ConfigurationTests
{
    [Fact]
    public void Registration_ValidatesMissingAndDuplicateFeatures()
    {
        Assert.Throws<ArgumentNullException>(() => CraftDataRegistration.AddCraftDbContext<DataContext>(null!, _ => { }, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddCraftDbContext<DataContext>((Action<DbContextOptionsBuilder>)null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddCraftDbContext<DataContext>(_ => { }, null!));
        Assert.Throws<ArgumentNullException>(() => CraftDataRegistration.AddCraftDbContext<DataContext>(null!, (_, _) => { }, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddCraftDbContext<DataContext>((Action<IServiceProvider, DbContextOptionsBuilder>)null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddCraftDbContext<DataContext>((_, _) => { }, null!));
        Assert.Throws<ArgumentNullException>(() => new CraftDataBuilder().AddFeature(null!));
        Assert.NotNull(new CraftDataBuilder().UseMultiTenancy());
        Assert.Throws<ArgumentNullException>(() => CraftDataOptionsExtensions.UseCraftData(null!, []));
        Assert.Throws<ArgumentNullException>(() => new DbContextOptionsBuilder().UseCraftData(null!));
        Assert.Throws<ArgumentException>(() => new DbContextOptionsBuilder().UseCraftData(new SoftDeleteFeature(), new SoftDeleteFeature()));
        Assert.Throws<ArgumentException>(() => new DbContextOptionsBuilder().UseCraftData([null!]));
        var services = new ServiceCollection();
        services.AddCraftDbContext<DataContext>(o => o.UseSqlite("Data Source=:memory:"), f => f.UseSoftDelete().UseSoftDelete());
        using var provider = services.BuildServiceProvider();
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<DataContext>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Registration_WithoutFeaturesPersistsPlainEntities(bool useServiceProvider)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync(token);
        ServiceCollection services = new();
        services.AddSingleton(connection);

        if (useServiceProvider)
            services.AddCraftDbContext<PlainContext>((provider, options) => options.UseSqlite(provider.GetRequiredService<SqliteConnection>()));
        else
            services.AddCraftDbContext<PlainContext>(options => options.UseSqlite(connection));

        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        PlainContext db = scope.ServiceProvider.GetRequiredService<PlainContext>();
        await db.Database.EnsureCreatedAsync(token);
        db.Rows.Add(new PlainRow());
        await db.SaveChangesAsync(token);

        Assert.Empty(db.Persistence.ModelKey);
        Assert.Single(await db.Rows.ToListAsync(token));
    }

    [Fact]
    public void AppendFeature_PreservesExistingFeaturesAndValidatesArguments()
    {
        DbContextOptionsBuilder<DataContext> options = new();
        options.UseSqlite("Data Source=:memory:");
        TenantFeature<string> tenant = new(new Tenant("a"));
        SoftDeleteFeature softDelete = new();

        Assert.Throws<ArgumentNullException>(() => CraftDataOptionsExtensions.AddCraftDataFeature(null!, tenant));
        Assert.Throws<ArgumentNullException>(() => options.AddCraftDataFeature(null!));
        Assert.Same(options, options.AddCraftDataFeature(tenant));
        Assert.Same(options, options.AddCraftDataFeature(softDelete));
        Assert.Throws<ArgumentException>(() => options.AddCraftDataFeature(new SoftDeleteFeature()));
        using DataContext context = new(options.Options);
        Assert.Same(tenant, context.Persistence.FindFeature<TenantFeature<string>>());
        Assert.Same(softDelete, context.Persistence.FindFeature<SoftDeleteFeature>());
    }

    [Fact]
    public void Tenancy_RequiresEstablishedIdentityAndSnapshotsIt()
    {
        Assert.Throws<ArgumentNullException>(() => new TenantFeature<string>(null!));
        Assert.Throws<InvalidOperationException>(() => new TenantFeature<string>(new Tenant(" ")).TenantId);
        Assert.Throws<InvalidOperationException>(() => new TenantFeature<string>(new Tenant("a") { IsAvailable = false }).TenantId);
        var tenant = new Tenant("a");
        var feature = new TenantFeature<string>(tenant);
        tenant.Id = "b";
        Assert.Equal("a", feature.TenantId);
        var options = new DbContextOptionsBuilder<DataContext>().UseSqlite("Data Source=:memory:");
        options.UseCraftData(new SoftDeleteFeature());
        var diagnostic = string.Join(" ", options.Options.Extensions.Select(e => e.Info.LogFragment));
        Assert.Contains("CraftData", diagnostic);
        Assert.DoesNotContain("Data Source", diagnostic);
        using var db = new DataContext(options.Options);
        Assert.Throws<InvalidOperationException>(() => db.Model);
    }

    [Fact]
    public async Task MigrationModel_DoesNotNeedAnActiveTenantButRuntimeAccessDoes()
    {
        var options = new DbContextOptionsBuilder<DataContext>().UseSqlite("Data Source=:memory:");
        options.UseCraftData(new TenantFeature<string>(new Tenant("unused") { IsAvailable = false }));
        using var db = new DataContext(options.Options);
        Assert.Contains("TenantId", db.Database.GenerateCreateScript());
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => db.Documents.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Contains("non-default tenant", error.ToString());
        db.Add(new Document());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Model_RejectsImplicitSoftDeleteCascades()
    {
        var options = new DbContextOptionsBuilder<CascadeContext>().UseSqlite("Data Source=:memory:");
        options.UseCraftData(new SoftDeleteFeature());
        var diagnostic = string.Join(" ", options.Options.Extensions.Select(e => e.Info.LogFragment));
        Assert.Contains("CraftData", diagnostic);
        Assert.DoesNotContain("Data Source", diagnostic);
        using var db = new CascadeContext(options.Options);
        Assert.Throws<InvalidOperationException>(() => db.Model);
    }

    [Fact]
    public async Task TenantRegistration_ResolvesScopedContextIdentity()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        var services = new ServiceCollection();
        services.AddScoped<ICurrentTenant<string>>(_ => new Tenant("scoped"));
        services.AddCraftDbContext<DataContext>(o => o.UseSqlite(connection), f => f.UseMultiTenancy<string>().UseSoftDelete().UseVersioning().UseConcurrency());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        using var db = scope.ServiceProvider.GetRequiredService<DataContext>();
        Assert.Equal("scoped", db.Persistence.FindFeature<TenantFeature<string>>()!.TenantId);
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        db.Add(new Document());
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.Single(await db.Documents.ToListAsync(TestContext.Current.CancellationToken));
    }

    private sealed class PlainContext(DbContextOptions<PlainContext> options) : CraftDbContext(options)
    {
        public DbSet<PlainRow> Rows => Set<PlainRow>();
    }

    private sealed class PlainRow
    {
        public int Id { get; set; }
    }

    private sealed class CascadeContext(DbContextOptions<CascadeContext> options) : CraftDbContext(options)
    {
        protected override void ConfigureModel(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Dependent>().HasOne(d => d.Parent).WithMany().HasForeignKey(d => d.ParentId).OnDelete(DeleteBehavior.Cascade);
    }
    private sealed class Parent : ISoftDelete { public int Id { get; set; } public bool IsDeleted { get; set; } }
    private sealed class Dependent { public int Id { get; set; } public int ParentId { get; set; } public Parent Parent { get; set; } = null!; }
}
