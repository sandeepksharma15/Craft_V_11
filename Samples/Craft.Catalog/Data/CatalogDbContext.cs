using Craft.Auditing.Model;
using Craft.Catalog.Models;
using Craft.Data;
using Microsoft.EntityFrameworkCore;

namespace Craft.Catalog.Data;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : CraftDbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<AuditTrail> AuditTrails => Set<AuditTrail>();

    protected override void ConfigureModel(ModelBuilder model)
    {
        model.Entity<Product>().Property(product => product.Name).HasMaxLength(100);
        model.Entity<Product>().Property(product => product.Category).HasMaxLength(60);
    }
}
