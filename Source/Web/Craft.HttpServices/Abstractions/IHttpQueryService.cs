using Craft.Core.Pagination;
using Craft.QuerySpec;

namespace Craft.HttpServices;

public interface IHttpQueryService<TResponse>
{
    Task<HttpResult<Page<TResponse>>> SearchAsync(QueryRequest request, CancellationToken cancellationToken = default);

    Task<HttpResult<long>> QueryCountAsync(QueryRequest request, CancellationToken cancellationToken = default);

    Task<HttpResult<bool>> QueryAnyAsync(QueryRequest request, CancellationToken cancellationToken = default);
}

public interface IHttpQueryService<TResponse, TCreate, TUpdate, TKey>
    : IHttpCrudService<TResponse, TCreate, TUpdate, TKey>, IHttpQueryService<TResponse>
    where TCreate : class
    where TUpdate : class
    where TKey : notnull
{
}

public interface IHttpQueryService<TResponse, TCreate, TUpdate>
    : IHttpQueryService<TResponse, TCreate, TUpdate, KeyType>, IHttpCrudService<TResponse, TCreate, TUpdate>
    where TCreate : class
    where TUpdate : class
{
}
