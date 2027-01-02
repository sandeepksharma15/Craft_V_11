using System.Collections.Concurrent;
using System.Collections.Immutable;

namespace Craft.Search.Advanced;

public sealed record SearchOwner(string Scope, string Subject)
{
    public void Validate() => new SearchKey(Scope, "owner", Subject).Validate();
}

public enum SearchMode { Lexical, Semantic, Hybrid }

public sealed record SearchPlan(SearchQuery Query, string Language = "en", SearchMode Mode = SearchMode.Lexical)
{
    public SearchSyntax Syntax { get; init; }
}

public sealed record SearchStamp(SearchKey Key, long Revision);

public sealed record SavedSearch(Guid Id, string Name, SearchPlan Plan, bool Alerts, int Version,
    ImmutableArray<SearchStamp> Seen);

public interface ISavedSearchStore
{
    Task<IReadOnlyList<SavedSearch>> ListAsync(SearchOwner owner, CancellationToken token = default);
    Task<bool> TrySaveAsync(SearchOwner owner, SavedSearch item, CancellationToken token = default);
    Task DeleteAsync(SearchOwner owner, Guid id, CancellationToken token = default);
}

public sealed class MemorySavedSearchStore : ISavedSearchStore
{
    private readonly ConcurrentDictionary<(SearchOwner, Guid), SavedSearch> _items = new();

    public Task<IReadOnlyList<SavedSearch>> ListAsync(SearchOwner owner, CancellationToken token = default)
    {
        owner.Validate();
        token.ThrowIfCancellationRequested();
        SavedSearch[] items = _items.Where(pair => pair.Key.Item1 == owner).Select(pair => pair.Value)
            .OrderBy(item => item.Name, StringComparer.Ordinal).ToArray();
        return Task.FromResult<IReadOnlyList<SavedSearch>>(items);
    }

    public Task<bool> TrySaveAsync(SearchOwner owner, SavedSearch item, CancellationToken token = default)
    {
        owner.Validate();
        token.ThrowIfCancellationRequested();
        var key = (owner, item.Id);
        return Task.FromResult(item.Version == 1 ? _items.TryAdd(key, item) :
            _items.TryGetValue(key, out SavedSearch? previous) && previous.Version == item.Version - 1 &&
            _items.TryUpdate(key, item, previous));
    }

    public Task DeleteAsync(SearchOwner owner, Guid id, CancellationToken token = default)
    {
        owner.Validate();
        token.ThrowIfCancellationRequested();
        _items.TryRemove((owner, id), out _);
        return Task.CompletedTask;
    }
}

/// <summary>Use a freshly authorized search delegate per check. Store keys and versions, never titles.</summary>
public sealed class SavedSearches(ISavedSearchStore store)
{
    public async Task<SavedSearch> SaveAsync(SearchOwner owner, string name, SearchPlan plan,
        bool alerts, IEnumerable<SearchHit> baseline, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 200 || plan.Query.Vector is not null || plan.Query.Suggest || plan.Query.Text.Trim().Length is < 2 or > 200)
            throw new ArgumentException("Save a submitted query with a name of at most 200 characters.");

        SavedSearch item = new(Guid.NewGuid(), name, plan, alerts, 1, Stamps(owner, baseline));
        if (!await store.TrySaveAsync(owner, item, token))
            throw new InvalidOperationException("Search was not saved.");
        return item;
    }

    public async Task<IReadOnlyList<SearchHit>> CheckAsync(SearchOwner owner, Guid id,
        Func<SearchPlan, CancellationToken, Task<IReadOnlyList<SearchHit>>> search, CancellationToken token = default,
        Func<int, CancellationToken, Task>? notifyAsync = null)
    {
        SavedSearch? saved = (await store.ListAsync(owner, token)).SingleOrDefault(item => item.Id == id);
        if (saved is null || !saved.Alerts)
            return [];

        IReadOnlyList<SearchHit> hits = await search(saved.Plan, token);
        ImmutableArray<SearchStamp> seen = Stamps(owner, hits);
        SearchHit[] changes = hits.Where(hit => !saved.Seen.Contains(new(hit.Key, hit.Revision))).ToArray();
        if (seen.SequenceEqual(saved.Seen))
            return [];

        SavedSearch next = saved with { Seen = seen, Version = checked(saved.Version + 1) };
        if (changes.Length > 0 && notifyAsync is not null)
            await notifyAsync(next.Version, token);

        return await store.TrySaveAsync(owner, next, token) ? changes : [];
    }

    private static ImmutableArray<SearchStamp> Stamps(SearchOwner owner, IEnumerable<SearchHit> hits)
        => [.. hits.Select(hit => hit.Key.Scope == owner.Scope
            ? new SearchStamp(hit.Key, hit.Revision) : throw new UnauthorizedAccessException())];
}
