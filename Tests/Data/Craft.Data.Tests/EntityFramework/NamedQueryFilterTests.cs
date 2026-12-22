using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Craft.Data.Tests.EntityFramework;

public sealed class NamedQueryFilterTests
{
    [Fact]
    public void LegacyFilterHelpers_NamedFilter_RejectInsteadOfDroppingFilters()
    {
        DbContextOptions<NamedDbContext> options = new DbContextOptionsBuilder<NamedDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using NamedDbContext context = new(options);
        Expression<Func<NamedRow, bool>> condition = row => row.IsVisible;

        Assert.Throws<NotSupportedException>(() => context.Rows.GetQueryFilter());
        Assert.Throws<NotSupportedException>(() => context.Rows.ApplyQueryFilter(context.Rows));
        Assert.Throws<NotSupportedException>(() => context.Rows.RemoveFromQueryFilter(condition));
    }

    private sealed class NamedDbContext(DbContextOptions<NamedDbContext> options) : DbContext(options)
    {
        public DbSet<NamedRow> Rows => Set<NamedRow>();

        protected override void OnModelCreating(ModelBuilder model)
            => model.Entity<NamedRow>().HasQueryFilter("Visibility", row => row.IsVisible);
    }

    private sealed class NamedRow
    {
        public int Id { get; set; }
        public bool IsVisible { get; set; }
    }
}
