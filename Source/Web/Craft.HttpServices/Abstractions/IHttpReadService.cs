using Craft.Core.Pagination;

namespace Craft.HttpServices;

public interface IHttpReadService<TResponse, TKey>
    where TKey : notnull
{
    Task<HttpResult<TResponse>> GetAsync(TKey id, bool includeDetails = false,
        CancellationToken cancellationToken = default);

    Task<HttpResult<Page<TResponse>>> GetPageAsync(long page = 1, int? pageSize = null,
        bool includeDetails = false, CancellationToken cancellationToken = default);

    Task<HttpResult<long>> CountAsync(CancellationToken cancellationToken = default);

    Task<HttpResult<bool>> AnyAsync(CancellationToken cancellationToken = default);

    Task<HttpResult<bool>> ExistsAsync(TKey id, CancellationToken cancellationToken = default);
}

public interface IHttpReadService<TResponse> : IHttpReadService<TResponse, KeyType>
{
}
