namespace Craft.HttpServices.Abstractions;

public interface IHttpQueryReadService<TResponse, TKey>
    : IHttpReadService<TResponse, TKey>, IHttpQueryService<TResponse>
    where TKey : notnull
{
}

public interface IHttpQueryReadService<TResponse>
    : IHttpQueryReadService<TResponse, KeyType>, IHttpReadService<TResponse>
{
}
