using Craft.Auditing.Capture;
using Craft.Auditing.Configuration;
using Craft.Auditing.Persistence;
using Craft.Data;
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
        AuditTrailFactory audit = new(new CatalogAuditContext(new HttpContextAccessor()),
            Options.Create(new AuditOptions()), TimeProvider.System);
        options.UseCraftData(new SoftDeleteFeature(), new ConcurrencyFeature(), new AuditingFeature(audit));

        return new CatalogDbContext(options.Options);
    }
}
