using Craft.Auditing.Capture;
using Craft.Auditing.Configuration;
using Craft.Auditing.Persistence;
using Craft.Data;
using Craft.Core.Abstractions;
using Craft.MultiTenant;
using Craft.Outbox;
using Craft.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Options;

namespace Craft.Catalog.Data;

public sealed class CatalogDesignTimeFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<CatalogDbContext> options = new();
        options.UseSqlite("Data Source=catalog-design.db");
        using ServiceProvider provider = new ServiceCollection().AddCraftMultiTenant<long>().BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        ICurrentTenant<long> tenant = scope.ServiceProvider.GetRequiredService<ICurrentTenant<long>>();
        AuditTrailFactory audit = new(new CatalogAuditContext(new HttpContextAccessor(), tenant),
            Options.Create(new AuditOptions()), TimeProvider.System);
        options.UseCraftData(new TenantFeature<long>(tenant), new SoftDeleteFeature(), new ConcurrencyFeature(), new AuditingFeature(audit), OutboxFeature.ForTenant(tenant), NotificationFeature.ForTenant(tenant));

        return new CatalogDbContext(options.Options);
    }
}
