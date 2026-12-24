using System.Linq.Expressions;
using Craft.AspNetCore.Authorization;
using Craft.Core.Pagination;
using Craft.Domain.Abstractions;
using Craft.QuerySpec;
using Craft.Repositories;
using MapsterMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Craft.Controllers;

public abstract class QuerySoftDeleteEntityController<TEntity, TResponse, TCreate, TUpdate, TKey> : SoftDeleteEntityController<TEntity, TResponse, TCreate, TUpdate, TKey>
    where TEntity : class, IEntity<TKey>, ISoftDelete
    where TCreate : class
    where TUpdate : class
    where TKey : notnull
{
    private readonly int _maximumPageSize;
    private readonly IQueryReadRepository<TEntity, TKey> _queries;

    protected QuerySoftDeleteEntityController(IQueryRepository<TEntity, TKey> repository,
        IOptions<RepositoryOptions> options, IMapper mapper) : this(repository, repository, options, mapper) { }

    protected QuerySoftDeleteEntityController(IQueryReadRepository<TEntity, TKey> queryRepository, IRepository<TEntity, TKey> repository,
        IOptions<RepositoryOptions> options, IMapper mapper) : base(repository, options, mapper)
    {
        ArgumentNullException.ThrowIfNull(queryRepository);
        _queries = queryRepository;
        _maximumPageSize = options.Value.MaximumPageSize;
    }

    protected abstract QueryPolicy<TEntity> QueryPolicy { get; }

    protected abstract Expression<Func<TEntity, TResponse>> Projection { get; }

    [HttpPost("query")]
    [CrudAction(CrudOperation.Read)]
    public virtual Task<ActionResult<Page<TResponse>>> SearchAsync([FromBody] QueryRequest request,
        CancellationToken cancellationToken = default)
        => QueryEndpoints.SearchAsync(this, _queries, QueryPolicy, Projection, request, _maximumPageSize, cancellationToken);

    [HttpPost("query/count")]
    [CrudAction(CrudOperation.Read)]
    public virtual Task<ActionResult<long>> QueryCountAsync([FromBody] QueryRequest request,
        CancellationToken cancellationToken = default)
        => QueryEndpoints.CountAsync(this, _queries, QueryPolicy, request, cancellationToken);

    [HttpPost("query/any")]
    [CrudAction(CrudOperation.Read)]
    public virtual Task<ActionResult<bool>> QueryAnyAsync([FromBody] QueryRequest request,
        CancellationToken cancellationToken = default)
        => QueryEndpoints.AnyAsync(this, _queries, QueryPolicy, request, cancellationToken);
}

public abstract class QuerySoftDeleteEntityController<TEntity, TResponse, TCreate, TUpdate>(
    IQueryRepository<TEntity> repository, IOptions<RepositoryOptions> options, IMapper mapper)
    : QuerySoftDeleteEntityController<TEntity, TResponse, TCreate, TUpdate, KeyType>(repository, options, mapper)
    where TEntity : class, IEntity, ISoftDelete
    where TCreate : class
    where TUpdate : class;
