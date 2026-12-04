using Craft.Core.Pagination;
using Craft.HttpServices.Models;
using Craft.QuerySpec;

namespace Craft.HttpServices.Abstractions;

public interface IHttpQueryService<TResponse>
{
    #region Public Methods

    Task<HttpResult<bool>> QueryAnyAsync(QueryRequest request, CancellationToken cancellationToken = default);

    Task<HttpResult<long>> QueryCountAsync(QueryRequest request, CancellationToken cancellationToken = default);

    Task<HttpResult<Page<TResponse>>> SearchAsync(QueryRequest request, CancellationToken cancellationToken = default);

    #endregion Public Methods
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
