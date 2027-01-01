using Application;
using Contracts;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

public abstract class RecordRepository(RecordsDb db, string module) : IRecordRepository
{
    private IQueryable<BusinessRecord> Owned(Owner owner)
        => db.Records.Where(x => x.Module == module && x.Scope == owner.Scope && x.Account == owner.Account);

    public Task<BusinessRecord?> FindAsync(Owner owner, long id, CancellationToken token)
        => Owned(owner).SingleOrDefaultAsync(x => x.Id == id, token);

    public async Task<RecordPage<BusinessRecord>> ListAsync(Owner owner, RecordQuery query, CancellationToken token)
    {
        IQueryable<BusinessRecord> rows = Owned(owner).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string term = query.Search.Trim().ToLowerInvariant();
            rows = rows.Where(x => x.Name.ToLower().Contains(term) || x.Category.ToLower().Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(query.Name))
        {
            string name = query.Name.Trim().ToLowerInvariant();
            rows = rows.Where(x => x.Name.ToLower().Contains(name));
        }
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            string category = query.Category.Trim().ToLowerInvariant();
            rows = rows.Where(x => x.Category.ToLower().Contains(category));
        }

        long total = await rows.LongCountAsync(token);
        IOrderedQueryable<BusinessRecord> sorted = (query.Sort, query.Descending) switch
        {
            ("Name", true) => rows.OrderByDescending(x => x.Name),
            ("Name", false) => rows.OrderBy(x => x.Name),
            ("Category", true) => rows.OrderByDescending(x => x.Category),
            ("Category", false) => rows.OrderBy(x => x.Category),
            ("Active", true) => rows.OrderByDescending(x => x.Active),
            ("Active", false) => rows.OrderBy(x => x.Active),
            _ => rows.OrderByDescending(x => x.Id)
        };

        BusinessRecord[] items = await sorted.ThenBy(x => x.Id).Skip((query.Page - 1) * query.Size)
            .Take(query.Size).ToArrayAsync(token);
        return RecordPage<BusinessRecord>.FromWindow(items, total, query);
    }

    public async Task<bool> CommitAsync(BusinessRecord row, bool delete, CancellationToken token)
    {
        if (delete)
            db.Remove(row);
        else if (db.Entry(row).State == EntityState.Detached)
            db.Add(row);

        try
        {
            await db.SaveChangesAsync(token);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
