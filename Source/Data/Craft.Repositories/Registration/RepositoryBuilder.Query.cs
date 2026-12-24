using Craft.Data;
using Craft.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Repositories;

public sealed partial class RepositoryBuilder<TContext> where TContext : DbContext, ICraftDbContext
{
    public RepositoryBuilder<TContext> AddQuery<TEntity, TKey>()
        where TEntity : class, IEntity<TKey>
        where TKey : notnull
        => AddQueryCustom<TEntity, TKey, QueryRepository<TEntity, TKey, TContext>>();

    public RepositoryBuilder<TContext> AddQueryCustom<TEntity, TKey, TRepository>()
        where TEntity : class, IEntity<TKey>
        where TKey : notnull
        where TRepository : QueryRepository<TEntity, TKey, TContext>
    {
        AddCustom<TEntity, TKey, TRepository>();
        Services.AddScoped<IQueryReadRepository<TEntity, TKey>>(provider => provider.GetRequiredService<TRepository>());
        Services.AddScoped<IQueryRepository<TEntity, TKey>>(provider => provider.GetRequiredService<TRepository>());

        return this;
    }

    public RepositoryBuilder<TContext> AddQuery<TEntity>() where TEntity : class, IEntity
    {
        AddQueryCustom<TEntity, KeyType, QueryRepository<TEntity, TContext>>();
        Services.AddScoped<IQueryRepository<TEntity>>(provider => provider.GetRequiredService<QueryRepository<TEntity, TContext>>());
        Services.AddScoped<IQueryReadRepository<TEntity>>(provider => provider.GetRequiredService<QueryRepository<TEntity, TContext>>());
        Services.AddScoped<IRepository<TEntity>>(provider => provider.GetRequiredService<QueryRepository<TEntity, TContext>>());
        Services.AddScoped<IReadRepository<TEntity>>(provider => provider.GetRequiredService<QueryRepository<TEntity, TContext>>());

        return this;
    }
}
