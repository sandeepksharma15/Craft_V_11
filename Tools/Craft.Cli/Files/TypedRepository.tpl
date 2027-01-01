using Application;
using Contracts;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using DomainRow = global::__Namespace__.__Entity__;

namespace CraftModules.__Module__;

internal sealed class __Entity__Mapping : IEntityTypeConfiguration<DomainRow>
{
    public void Configure(EntityTypeBuilder<DomainRow> row)
    {
        row.ToTable("__Table__");
        row.Property<string>("Scope").HasMaxLength(100);
        row.Property<string>("Account").HasMaxLength(128);
        row.HasKey("Scope", "Account", "Id");
        row.Property(x => x.Id).ValueGeneratedNever();
        row.Property(x => x.Revision).IsConcurrencyToken();
__Mapping__
    }
}

public sealed class __Entity__Repository(RecordsDb db) : IEntityRepository<DomainRow>
{
    private IQueryable<DomainRow> Owned(Owner owner)
        => db.Set<DomainRow>().Where(row => EF.Property<string>(row, "Scope") == owner.Scope
            && EF.Property<string>(row, "Account") == owner.Account__ParentFilter__);

    public Task<DomainRow?> FindAsync(Owner owner, long id, CancellationToken token)
        => Owned(owner).SingleOrDefaultAsync(row => row.Id == id, token);

    public async Task<RecordPage<DomainRow>> ListAsync(Owner owner, RecordQuery query, CancellationToken token)
    {
        IQueryable<DomainRow> rows = Owned(owner).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string term = query.Search.Trim().ToLowerInvariant();
            rows = rows.Where(row => __Search__);
        }

        long total = await rows.LongCountAsync(token);
        IOrderedQueryable<DomainRow> order = (query.Sort, query.Descending) switch
        {
__Ordering__
            _ => rows.OrderByDescending(row => row.Id)
        };
        DomainRow[] items = await order.ThenBy(row => row.Id).Skip((query.Page - 1) * query.Size)
            .Take(query.Size).ToArrayAsync(token);
        return RecordPage<DomainRow>.FromWindow(items, total, query);
    }

    public async Task<Outcome> CommitAsync(Owner owner, DomainRow row, bool delete, CancellationToken token)
    {
__Guard__
        if (delete)
            db.Remove(row);
        else if (db.Entry(row).State == EntityState.Detached)
        {
            var entry = db.Entry(row);
            entry.Property("Scope").CurrentValue = owner.Scope;
            entry.Property("Account").CurrentValue = owner.Account;
__ParentValue__
            entry.State = EntityState.Added;
        }

        try
        {
            await db.SaveChangesAsync(token);
            return Outcome.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome.Conflict;
        }
__Conflict__
    }
}
