using Craft.Core.Pagination;
using Craft.HttpServices.Models;

namespace Craft.HttpServices.Abstractions;

public interface IHttpReadService<TResponse, TKey>
    where TKey : notnull
{
    #region Public Methods

    Task<HttpResult<bool>> AnyAsync(CancellationToken cancellationToken = default);

    Task<HttpResult<long>> CountAsync(CancellationToken cancellationToken = default);

    Task<HttpResult<bool>> ExistsAsync(TKey id, CancellationToken cancellationToken = default);

    Task<HttpResult<TResponse>> GetAsync(TKey id, bool includeDetails = false,
                    CancellationToken cancellationToken = default);

    Task<HttpResult<Page<TResponse>>> GetPageAsync(long page = 1, int? pageSize = null,
        bool includeDetails = false, CancellationToken cancellationToken = default);

    #endregion Public Methods
}

public interface IHttpReadService<TResponse> : IHttpReadService<TResponse, KeyType>
{
}
