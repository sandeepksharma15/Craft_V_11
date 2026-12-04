namespace Craft.HttpServices.Abstractions;

public interface IHttpQuerySoftDeleteService<TResponse, TCreate, TUpdate, TKey>
    : IHttpSoftDeleteService<TResponse, TCreate, TUpdate, TKey>, IHttpQueryService<TResponse>
    where TCreate : class
    where TUpdate : class
    where TKey : notnull
{
}

public interface IHttpQuerySoftDeleteService<TResponse, TCreate, TUpdate>
    : IHttpQuerySoftDeleteService<TResponse, TCreate, TUpdate, KeyType>, IHttpSoftDeleteService<TResponse, TCreate, TUpdate>
    where TCreate : class
    where TUpdate : class
{
}
