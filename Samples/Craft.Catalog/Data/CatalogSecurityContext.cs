using Craft.Identity.Models;
using Craft.Permissions;
using Craft.IdentityEF.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Craft.Catalog.Data;

public sealed class CatalogSecurityContext(DbContextOptions<CatalogSecurityContext> options)
    : CraftSecurityDbContext<CraftUser<long>, CraftRole<long>, long, long>(options);

public sealed class CatalogSecurityDesignTimeFactory : IDesignTimeDbContextFactory<CatalogSecurityContext>
{
    public CatalogSecurityContext CreateDbContext(string[] args)
        {
        DbContextOptionsBuilder<CatalogSecurityContext> options = new();
        options.UseSqlite("Data Source=catalog-security-design.db").UseCraftPermissionStorage<CraftUser<long>, long, long>();
        return new(options.Options);
    }
}
