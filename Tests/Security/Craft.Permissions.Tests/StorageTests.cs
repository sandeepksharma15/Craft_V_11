using Craft.Core.Abstractions;
using Craft.Identity.Models;
using Craft.IdentityEF.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace Craft.Permissions.Tests;

public sealed class StorageTests
{
    private static PermissionCatalog Catalog(bool upgraded = false) => new(
        upgraded ? [new("orders.read", "Read"), new("orders.approve", "Approve"), new("platform.audit", "Audit", Scopes: PermissionScope.Platform)]
            : [new("orders.read", "Read"), new("orders.write", "Write"), new("orders.approve", "Approve"), new("platform.audit", "Audit", Scopes: PermissionScope.Platform)],
        [
            new("admin", "Admin", PermissionScope.Tenant, upgraded
                ? [PermissionCatalog.ManageRoles, PermissionCatalog.AssignRoles, "orders.read"]
                : [PermissionCatalog.ManageRoles, PermissionCatalog.AssignRoles, "orders.read", "orders.write"]),
            new("reader", "Reader", PermissionScope.Tenant, ["orders.read"], true),
            new("approver", "Approver", PermissionScope.Tenant, ["orders.approve"], true),
            new("platform", "Platform", PermissionScope.Platform, ["platform.audit"]),
            new("standalone", "Standalone", PermissionScope.Application, ["orders.read"])
        ]);

    public static TheoryData<string> Providers()
    {
        TheoryData<string> providers = ["Sqlite"];
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_SQLSERVER")))
            providers.Add("SqlServer");
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL"))
            || Environment.GetEnvironmentVariable("CRAFT_REQUIRE_POSTGRESQL") == "1")
            providers.Add("PostgreSql");
        return providers;
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task RoleLifecycle_EnforcesScopeDelegationAndMembershipEpoch(string provider)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using Database db = await Database.CreateAsync(provider, token);
        await using ServiceProvider host = db.Host(Catalog());
        IPermissionProvisioner<long, long> provisioner = host.GetRequiredService<IPermissionProvisioner<long, long>>();
        var actor = host.GetRequiredService<Actor>();
        var evaluator = host.GetRequiredService<IPermissionEvaluator>();
        var admin = host.GetRequiredService<IPermissionAdministration<long>>();

        Assert.Null(await evaluator.GetAccessAsync(cancellationToken: token));
        PermissionCatalogPlan plan = await provisioner.PlanAsync(token);
        Assert.True((await provisioner.ApplyAsync(plan, token)).IsSuccess);
        Assert.True((await provisioner.ApplyAsync(await provisioner.PlanAsync(token), token)).IsSuccess);
        Assert.True((await provisioner.AssignTenantRoleAsync(1, 1, "admin", token)).IsSuccess);
        Assert.True((await provisioner.AssignTenantRoleAsync(2, 2, "reader", token)).IsSuccess);
        Assert.False((await provisioner.ApplyAsync(plan, token)).IsSuccess); // stale reviewed plan
        Assert.True((await provisioner.AssignGlobalRoleAsync(1, PermissionScope.Platform, "platform", token)).IsSuccess);
        Assert.True((await provisioner.AssignGlobalRoleAsync(1, PermissionScope.Application, "standalone", token)).IsSuccess);
        Assert.False((await provisioner.AssignTenantRoleAsync(3, 1, "reader", token)).IsSuccess);
        Assert.True(await evaluator.CanAsync("orders.write", cancellationToken: token));
        Assert.False(await evaluator.CanAsync("platform.audit", PermissionScope.Platform, token));

        IReadOnlyList<RoleDefinition> roles = (await admin.ListRolesAsync(token)).Value;
        Guid reader = roles.Single(role => role.Code == "reader").Id;
        Guid approver = roles.Single(role => role.Code == "approver").Id;
        Guid privileged = roles.Single(role => role.Code == "admin").Id;
        Assert.False((await admin.AssignRoleAsync(1, reader, token)).IsSuccess);
        Assert.False((await admin.AssignRoleAsync(2, approver, token)).IsSuccess);
        Assert.False((await admin.AssignRoleAsync(2, privileged, token)).IsSuccess);
        Assert.False((await admin.UpdateRoleAsync(reader, new("Changed", ["orders.read"]), token)).IsSuccess);
        Assert.False((await admin.CreateRoleAsync(new("escalation", "Escalation", [PermissionCatalog.ManageRoles]), token)).IsSuccess);
        Assert.False((await admin.CreateRoleAsync(new("escalation", "Escalation", ["orders.approve"]), token)).IsSuccess);

        Guid custom = (await admin.CloneRoleAsync(new(reader, "reader", "Tenant reader"), token)).Value;
        Assert.True((await admin.UpdateRoleAsync(custom, new("Writer", ["orders.read", "orders.write"]), token)).IsSuccess);
        string before = (await evaluator.GetAccessAsync(cancellationToken: token))!.Revision;
        Assert.True((await admin.AssignRoleAsync(2, custom, token)).IsSuccess);
        Assert.NotEqual(before, (await evaluator.GetAccessAsync(cancellationToken: token))!.Revision);
        actor.UserId = 2;
        Assert.True(await evaluator.CanAsync("orders.write", cancellationToken: token));
        Assert.False((await admin.ListRolesAsync(token)).IsSuccess);
        actor.TenantId = 2;
        Assert.False(await evaluator.CanAsync("orders.write", cancellationToken: token));
        Assert.True(await evaluator.CanAsync("orders.read", cancellationToken: token));
        Assert.True((await provisioner.AssignTenantRoleAsync(2, 2, "admin", token)).IsSuccess);
        Assert.False((await admin.UpdateRoleAsync(custom, new("Foreign", ["orders.read"]), token)).IsSuccess);
        Assert.False((await admin.DeactivateRoleAsync(custom, token)).IsSuccess);
        Assert.False((await admin.AssignRoleAsync(3, custom, token)).IsSuccess);
        Assert.DoesNotContain((await admin.ListRolesAsync(token)).Value, role => role.Id == custom);
        actor.UserId = 1;
        Assert.Null(await evaluator.GetAccessAsync(cancellationToken: token));

        actor.TenantId = 0;
        Assert.Null(await evaluator.GetAccessAsync(cancellationToken: token));
        Assert.True(await evaluator.CanAsync("platform.audit", PermissionScope.Platform, token));
        Assert.True(await evaluator.CanAsync("orders.read", PermissionScope.Application, token));
        Assert.False(await evaluator.CanAsync("orders.write", PermissionScope.Application, token));
        Assert.True((await provisioner.RevokeGlobalRoleAsync(1, PermissionScope.Platform, "platform", token)).IsSuccess);
        Assert.False(await evaluator.CanAsync("platform.audit", PermissionScope.Platform, token));

        actor.TenantId = 1;
        actor.UserId = 2;
        await using (TestContextDb context = db.Context())
        {
            TenantMembership<long, long> member = await context.Memberships.SingleAsync(row => row.UserId == 2 && row.TenantId == 1, token);
            member.IsActive = false;
            await context.SaveChangesAsync(token);
            Assert.Null(await evaluator.GetAccessAsync(cancellationToken: token));
            member.IsActive = true;
            await context.SaveChangesAsync(token);
        }
        Assert.False(await evaluator.CanAsync("orders.read", cancellationToken: token));
        actor.UserId = 1;
        Assert.True((await admin.AssignRoleAsync(2, custom, token)).IsSuccess);
        Assert.True((await admin.RevokeRoleAsync(2, custom, token)).IsSuccess);
        actor.UserId = 2;
        Assert.False(await evaluator.CanAsync("orders.write", cancellationToken: token));
        actor.UserId = 1;
        Assert.True((await admin.AssignRoleAsync(2, custom, token)).IsSuccess);
        var temporary = await admin.CreateRoleAsync(new("temporary", "Temporary", ["orders.read"]), token);
        Assert.True(temporary.IsSuccess);
        Assert.True((await admin.AssignRoleAsync(2, temporary.Value, token)).IsSuccess);
        Assert.True((await admin.DeactivateRoleAsync(temporary.Value, token)).IsSuccess);
        Assert.False((await admin.CreateRoleAsync(new("temporary", "Reused", []), token)).IsSuccess);
        actor.UserId = 2;
        Assert.False(await evaluator.HasRoleAsync("tenant.temporary", cancellationToken: token));
        actor.UserId = 1;

        // An upgrade is explicit, denies stale application instances and removes retired custom grants.
        await using ServiceProvider upgradedHost = db.Host(Catalog(true));
        var updatedProvisioner = upgradedHost.GetRequiredService<IPermissionProvisioner<long, long>>();
        var updatedEvaluator = upgradedHost.GetRequiredService<IPermissionEvaluator>();
        Assert.Null(await updatedEvaluator.GetAccessAsync(cancellationToken: token));
        PermissionCatalogPlan upgrade = await updatedProvisioner.PlanAsync(token);
        Assert.Contains(upgrade.PermissionChanges, change => change.Code == "orders.write" && change.Next is null);
        Assert.True((await updatedProvisioner.ApplyAsync(upgrade, token)).IsSuccess);
        Assert.Null(await evaluator.GetAccessAsync(cancellationToken: token));
        upgradedHost.GetRequiredService<Actor>().UserId = 2;
        Assert.True(await updatedEvaluator.CanAsync("orders.read", cancellationToken: token));
        Assert.False(await updatedEvaluator.CanAsync("orders.write", cancellationToken: token));
        Assert.False((await provisioner.ApplyAsync(await provisioner.PlanAsync(token), token)).IsSuccess); // retired code cannot return
    }

    private sealed class Actor : ICurrentUser<long>, ICurrentTenant<long>
    {
        public long UserId { get; set; } = 1;
        public long TenantId { get; set; } = 1;
        public bool IsAuthenticated => UserId != 0;
        public string? Name => "test";
        public string? Identifier => null;
        public bool IsAvailable => TenantId != 0;
        bool ICurrentUser<long>.TryGetId(out long id) { id = UserId; return IsAuthenticated; }
        bool ICurrentTenant<long>.TryGetId(out long id) { id = TenantId; return IsAvailable; }
    }

    private sealed class TestContextDb(DbContextOptions<TestContextDb> options)
        : CraftSecurityDbContext<CraftUser<long>, CraftRole<long>, long, long>(options);

    private sealed class Database(SqliteConnection? keeper, Action<DbContextOptionsBuilder> configure) : IAsyncDisposable
    {
        public TestContextDb Context()
        {
            DbContextOptionsBuilder<TestContextDb> builder = new();
            Configure(builder);
            return new(builder.Options);
        }

        private void Configure(DbContextOptionsBuilder builder)
        {
            configure(builder);
            builder.UseCraftPermissionStorage<CraftUser<long>, long, long>();
        }

        public ServiceProvider Host(PermissionCatalog catalog)
        {
            ServiceCollection services = new();
            services.AddDbContextFactory<TestContextDb>(Configure);
            services.AddSingleton<Actor>();
            services.AddScoped<ICurrentUser<long>>(provider => provider.GetRequiredService<Actor>());
            services.AddScoped<ICurrentTenant<long>>(provider => provider.GetRequiredService<Actor>());
            services.AddCraftPermissions<TestContextDb, CraftUser<long>, CraftRole<long>, long, long>(catalog);
            return services.BuildServiceProvider();
        }

        public static async Task<Database> CreateAsync(string backend, CancellationToken token)
        {
            Database fixture;
            if (backend == "Sqlite")
            {
                SqliteConnection keeper = new($"Data Source=permissions-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
                await keeper.OpenAsync(token);
                fixture = new(keeper, options => options.UseSqlite(keeper.ConnectionString));
            }
            else if (backend == "SqlServer")
            {
                SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable("CRAFT_TEST_SQLSERVER"))
                { InitialCatalog = "craft_test_permissions_" + Guid.NewGuid().ToString("N") };
                fixture = new(null, options => options.UseSqlServer(connection.ConnectionString));
            }
            else
            {
                string connectionString = Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL")
                    ?? throw new InvalidOperationException("PostgreSQL connection string is required.");
                NpgsqlConnectionStringBuilder connection = new(connectionString)
                { Database = "craft_test_permissions_" + Guid.NewGuid().ToString("N") };
                fixture = new(null, options => options.UseNpgsql(connection.ConnectionString));
            }

            await using TestContextDb context = fixture.Context();
            await context.Database.EnsureCreatedAsync(token);
            for (int id = 1; id <= 3; id++)
            {
                CraftUser<long> user = new() { UserName = $"user-{id}", NormalizedUserName = $"USER-{id}", SecurityStamp = Guid.NewGuid().ToString("N") };
                context.Users.Add(user);
                await context.SaveChangesAsync(token);
                Assert.Equal(id, user.Id);
            }
            context.Tenants.AddRange(new() { Id = 1, Identifier = "main" }, new() { Id = 2, Identifier = "other" });
            context.Memberships.AddRange(new() { UserId = 1, TenantId = 1 }, new() { UserId = 2, TenantId = 1 },
                new() { UserId = 2, TenantId = 2 });
            await context.SaveChangesAsync(token);
            return fixture;
        }

        public async ValueTask DisposeAsync()
        {
            if (keeper is not null)
                await keeper.DisposeAsync();
            else
            {
                await using TestContextDb context = Context();
                await context.Database.EnsureDeletedAsync();
            }
        }
    }
}
