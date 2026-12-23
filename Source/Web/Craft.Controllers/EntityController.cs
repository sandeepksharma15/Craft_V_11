using Craft.AspNetCore.Authorization;
using Craft.Domain.Abstractions;
using Craft.Repositories;
using MapsterMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Craft.Controllers;

public abstract class EntityController<TEntity, TResponse, TCreate, TUpdate, TKey>(IRepository<TEntity, TKey> repository,
    IOptions<RepositoryOptions> options, IMapper mapper)
    : EntityReadController<TEntity, TResponse, TKey>(repository, options, mapper)
    where TEntity : class, IEntity<TKey>
    where TCreate : class
    where TUpdate : class
    where TKey : notnull
{
    #region Properties

    protected IRepository<TEntity, TKey> Repository { get; } = repository;

    #endregion Properties

    #region Methods

    /// <summary>
    /// Map only editable fields onto the tracked entity; preserve identity, ownership and
    /// concurrency fields.
    /// </summary>
    protected abstract void ApplyUpdate(TUpdate model, TEntity entity);

    protected ActionResult? CheckBatch(int count)
        => count < 1 || count > MaximumBatchSize
        ? Problem(statusCode: 400, title: "The batch size is outside the configured limits.") : null;

    protected virtual TEntity CreateEntity(TCreate model)
        => Mapper.Map<TCreate, TEntity>(model);

    protected async Task<(List<TEntity> Entities, ActionResult? Error)> LoadBatchAsync(IReadOnlyList<EntityReference<TKey>> references,
        EntityOperation operation, CancellationToken cancellationToken)
    {
        if (CheckBatch(references.Count) is { } sizeError)
            return ([], sizeError);
        if (references.Select(r => r.Id).Distinct().Count() != references.Count)
            return ([], Problem(statusCode: 400, title: "Batch IDs must be unique."));

        List<TEntity> entities = [with(references.Count)];
        foreach (EntityReference<TKey> reference in references)
        {
            TEntity? entity = operation == EntityOperation.Restore
                ? await Repository.LoadDeletedAsync(reference.Id, cancellationToken: cancellationToken)
                : await Repository.LoadForUpdateAsync(reference.Id, cancellationToken: cancellationToken);
            if (entity is null)
                return ([], NotFound());
            if (!await AuthorizeEntityAsync(entity, operation, cancellationToken))
                return ([], Forbid());
            if (CheckPrecondition(entity, reference.IfMatch) is { } error)
                return ([], error);

            entities.Add(entity);
        }

        return (entities, null);
    }

    [HttpPost]
    [CrudAction(CrudOperation.Create)]
    public virtual async Task<ActionResult<TResponse>> CreateAsync([FromBody] TCreate model, CancellationToken cancellationToken = default)
    {
        TEntity entity = CreateEntity(model);
        if (!await AuthorizeEntityAsync(entity, EntityOperation.Create, cancellationToken))
            return Forbid();

        _ = await Repository.AddAsync(entity, cancellationToken: cancellationToken);
        SetETag(entity);

        return CreatedAtAction(nameof(GetAsync), new { id = entity.Id }, MapResponse(entity));
    }

    [HttpPost("batch")]
    [CrudAction(CrudOperation.Create)]
    public virtual async Task<ActionResult<IReadOnlyList<TResponse>>> CreateBatchAsync([FromBody] IReadOnlyList<TCreate> models, CancellationToken cancellationToken = default)
    {
        if (CheckBatch(models.Count) is { } error)
            return error;

        TEntity[] entities = [.. models.Select(CreateEntity)];
        foreach (TEntity entity in entities)
            if (!await AuthorizeEntityAsync(entity, EntityOperation.Create, cancellationToken))
                return Forbid();

        _ = await Repository.AddRangeAsync(entities, cancellationToken: cancellationToken);
        return Ok(entities.Select(MapResponse).ToArray());
    }

    [HttpDelete("items/{id}")]
    [CrudAction(CrudOperation.Delete)]
    public virtual async Task<IActionResult> DeleteAsync([FromRoute] TKey id, CancellationToken cancellationToken = default)
    {
        TEntity? entity = await Repository.LoadForUpdateAsync(id, cancellationToken: cancellationToken);
        if (entity is null)
            return NotFound();
        if (!await AuthorizeEntityAsync(entity, EntityOperation.Delete, cancellationToken))
            return Forbid();
        if (CheckPrecondition(entity, Request.Headers.IfMatch.ToString()) is { } error)
            return error;

        _ = await Repository.DeleteAsync(entity, cancellationToken: cancellationToken);
        SetETag(entity);

        return NoContent();
    }

    [HttpPost("batch/delete")]
    [CrudAction(CrudOperation.Delete)]
    public virtual async Task<IActionResult> DeleteBatchAsync([FromBody] IReadOnlyList<EntityReference<TKey>> references, CancellationToken cancellationToken = default)
    {
        (List<TEntity> entities, ActionResult? error) = await LoadBatchAsync(references, EntityOperation.Delete, cancellationToken);
        if (error is not null)
            return error;

        _ = await Repository.DeleteRangeAsync(entities, cancellationToken: cancellationToken);
        return NoContent();
    }

    [HttpPut("items/{id}")]
    [CrudAction(CrudOperation.Update)]
    public virtual async Task<ActionResult<TResponse>> UpdateAsync([FromRoute] TKey id, [FromBody] TUpdate model, CancellationToken cancellationToken = default)
    {
        TEntity? entity = await Repository.LoadForUpdateAsync(id, cancellationToken: cancellationToken);
        if (entity is null)
            return NotFound();
        if (!await AuthorizeEntityAsync(entity, EntityOperation.Update, cancellationToken))
            return Forbid();
        if (CheckPrecondition(entity, Request.Headers.IfMatch.ToString()) is { } error)
            return error;

        ApplyUpdate(model, entity);

        _ = await Repository.UpdateAsync(entity, cancellationToken: cancellationToken);
        SetETag(entity);

        return Ok(MapResponse(entity));
    }

    [HttpPut("batch")]
    [CrudAction(CrudOperation.Update)]
    public virtual async Task<ActionResult<IReadOnlyList<TResponse>>> UpdateBatchAsync([FromBody] IReadOnlyList<EntityUpdate<TKey, TUpdate>> models, CancellationToken cancellationToken = default)
    {
        (List<TEntity> entities, ActionResult? error) = await LoadBatchAsync([.. models.Select(m => new EntityReference<TKey>(m.Id, m.IfMatch))], EntityOperation.Update, cancellationToken);
        if (error is not null)
            return error;
        for (int index = 0; index < entities.Count; index++)
            ApplyUpdate(models[index].Model, entities[index]);

        _ = await Repository.UpdateRangeAsync(entities, cancellationToken: cancellationToken);
        return Ok(entities.Select(MapResponse).ToArray());
    }

    #endregion Methods
}

public abstract class EntityController<TEntity, TResponse, TCreate, TUpdate>(IRepository<TEntity> repository,
    IOptions<RepositoryOptions> options, IMapper mapper)
    : EntityController<TEntity, TResponse, TCreate, TUpdate, KeyType>(repository, options, mapper)
    where TEntity : class, IEntity
    where TCreate : class
    where TUpdate : class;
