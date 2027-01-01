using Contracts;

namespace Application;

public interface IEntityRepository<TEntity> where TEntity : class
{
    Task<RecordPage<TEntity>> ListAsync(Owner owner, RecordQuery query, CancellationToken token);
    Task<TEntity?> FindAsync(Owner owner, long id, CancellationToken token);
    Task<Outcome> CommitAsync(Owner owner, TEntity row, bool delete, CancellationToken token);
}
