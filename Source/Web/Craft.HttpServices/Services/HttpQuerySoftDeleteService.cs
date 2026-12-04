using Craft.Core.Pagination;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.HttpServices.Options;
using Craft.QuerySpec;
using MapsterMapper;

namespace Craft.HttpServices.Services;

public class HttpQuerySoftDeleteService<TResponse, TCreate, TUpdate, TKey>(HttpClient client, string endpoint,
    IMapper mapper, HttpServiceOptions? options = null)
    : HttpSoftDeleteService<TResponse, TCreate, TUpdate, TKey>(client, endpoint, mapper, options),
    IHttpQuerySoftDeleteService<TResponse, TCreate, TUpdate, TKey>
    where TCreate : class
    where TUpdate : class
    where TKey : notnull
{
    #region Public Methods

    public virtual Task<HttpResult<bool>> QueryAnyAsync(QueryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return SendAsync<bool>(HttpMethod.Post, $"{Endpoint}/query/any", request, cancellationToken: cancellationToken);
    }

    public virtual Task<HttpResult<long>> QueryCountAsync(QueryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return SendAsync<long>(HttpMethod.Post, $"{Endpoint}/query/count", request, cancellationToken: cancellationToken);
    }

    public virtual Task<HttpResult<Page<TResponse>>> SearchAsync(QueryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return SendAsync<Page<TResponse>>(HttpMethod.Post, $"{Endpoint}/query", request, cancellationToken: cancellationToken);
    }

    #endregion Public Methods
}

public class HttpQuerySoftDeleteService<TResponse, TCreate, TUpdate>(HttpClient client, string endpoint,
    IMapper mapper, HttpServiceOptions? options = null)
    : HttpQuerySoftDeleteService<TResponse, TCreate, TUpdate, KeyType>(client, endpoint, mapper, options),
    IHttpQuerySoftDeleteService<TResponse, TCreate, TUpdate>
    where TCreate : class
    where TUpdate : class;
