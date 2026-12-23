using Craft.Core.Results;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using System.Net.Http.Headers;

namespace Craft.Blazor.MudBlazor;

public sealed record VersionedItem<T, TKey>(TKey Id, T Value, string? ETag);

/// <summary>Explicit typed writes using the version captured when the item was read.</summary>
public sealed class CrudOperations<T, TCreate, TUpdate, TKey>(
    IHttpCrudService<T, TCreate, TUpdate, TKey> service, bool requireETag = true)
    where TCreate : class
    where TUpdate : class
    where TKey : notnull
{
    public async Task<HttpResult<VersionedItem<T, TKey>>> LoadAsync(TKey id, CancellationToken cancellationToken = default)
    {
        HttpResult<T> response = await service.GetAsync(id, cancellationToken: cancellationToken);
        return response.Map(value => new VersionedItem<T, TKey>(id, value, response.Response.ETag));
    }

    public Task<HttpResult<T>> CreateAsync(TCreate model, CancellationToken cancellationToken = default)
        => service.CreateAsync(model, cancellationToken);

    public async Task<HttpResult<VersionedItem<T, TKey>>> UpdateAsync(VersionedItem<T, TKey> original, TUpdate model,
        CancellationToken cancellationToken = default)
    {
        if (!Valid(original.ETag))
            return new(Result<VersionedItem<T, TKey>>.Failure(MissingVersion()), new());

        HttpResult<T> response = await service.UpdateAsync(original.Id, model, original.ETag, cancellationToken);
        return response.Map(value => new VersionedItem<T, TKey>(original.Id, value, response.Response.ETag));
    }

    public Task<HttpResult> DeleteAsync(VersionedItem<T, TKey> original, CancellationToken cancellationToken = default)
        => Valid(original.ETag)
            ? service.DeleteAsync(original.Id, original.ETag, cancellationToken)
            : Task.FromResult(new HttpResult(Result.Failure(MissingVersion()), new()));

    private bool Valid(string? etag) => etag is null ? !requireETag
        : EntityTagHeaderValue.TryParse(etag, out EntityTagHeaderValue? parsed) && !parsed.IsWeak && parsed.Tag != "*";

    private static Error MissingVersion()
        => new("version.required", "Reload the item before saving or deleting.", ErrorKind.Conflict);
}
