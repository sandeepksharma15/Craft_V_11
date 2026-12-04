using Craft.HttpServices.Models;

namespace Craft.HttpServices.Abstractions;

public interface IHttpSoftDeleteService<TResponse, TCreate, TUpdate, TKey> : IHttpCrudService<TResponse, TCreate, TUpdate, TKey>
    where TCreate : class
    where TUpdate : class
    where TKey : notnull
{
    #region Public Methods

    Task<HttpResult<TResponse>> GetDeletedAsync(TKey id, CancellationToken cancellationToken = default);

    Task<HttpResult<TResponse>> RestoreAsync(TKey id, string? ifMatch = null, CancellationToken cancellationToken = default);

    Task<HttpResult<IReadOnlyList<TResponse>>> RestoreBatchAsync(IReadOnlyList<EntityReference<TKey>> references,
        CancellationToken cancellationToken = default);

    #endregion Public Methods
}

public interface IHttpSoftDeleteService<TResponse, TCreate, TUpdate> : IHttpSoftDeleteService<TResponse, TCreate, TUpdate, KeyType>, IHttpCrudService<TResponse, TCreate, TUpdate>
    where TCreate : class
    where TUpdate : class
{
}
