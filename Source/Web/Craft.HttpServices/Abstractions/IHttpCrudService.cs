namespace Craft.HttpServices;

public interface IHttpCrudService<TResponse, TCreate, TUpdate, TKey> : IHttpReadService<TResponse, TKey>
    where TCreate : class
    where TUpdate : class
    where TKey : notnull
{
    Task<HttpResult<TResponse>> CreateAsync(TCreate model, CancellationToken cancellationToken = default);

    Task<HttpResult<TResponse>> UpdateAsync(TKey id, TUpdate model, string? ifMatch = null,
        CancellationToken cancellationToken = default);

    Task<HttpResult> DeleteAsync(TKey id, string? ifMatch = null, CancellationToken cancellationToken = default);

    Task<HttpResult<IReadOnlyList<TResponse>>> CreateBatchAsync(IReadOnlyList<TCreate> models,
        CancellationToken cancellationToken = default);

    Task<HttpResult<IReadOnlyList<TResponse>>> UpdateBatchAsync(IReadOnlyList<EntityUpdate<TKey, TUpdate>> models,
        CancellationToken cancellationToken = default);

    Task<HttpResult> DeleteBatchAsync(IReadOnlyList<EntityReference<TKey>> references,
        CancellationToken cancellationToken = default);
}

public interface IHttpCrudService<TResponse, TCreate, TUpdate> : IHttpCrudService<TResponse, TCreate, TUpdate, KeyType>, IHttpReadService<TResponse>
    where TCreate : class
    where TUpdate : class
{
}
