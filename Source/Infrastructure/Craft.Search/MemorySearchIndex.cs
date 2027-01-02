using System.Collections.Concurrent;

namespace Craft.Search;

/// <summary>For bounded, process-local catalogs. Matches all terms and weights title words above body words.</summary>
public sealed class MemorySearchIndex : SearchIndex
{
    public override SearchSyntax Syntax => SearchSyntax.AllWords;

    private readonly ConcurrentDictionary<SearchKey, Entry> _entries = new();

    protected override Task WriteAsync(SearchChange change, CancellationToken token)
    {
        Entry next = new(change, Words(change.Content?.Title ?? ""), Words(change.Content?.Body ?? ""));
        _entries.AddOrUpdate(change.Key, next, (_, old) => old.Change.Revision < change.Revision ? next : old);
        return Task.CompletedTask;
    }

    protected override Task<IReadOnlyList<Candidate>> FindAsync(string scope, string[] permissions,
        SearchQuery query, CancellationToken token)
    {
        string[] terms = Words(query.Text);
        List<Candidate> matches = [];
        foreach (Entry entry in _entries.Values)
        {
            token.ThrowIfCancellationRequested();
            SearchChange change = entry.Change;
            if (change.Content is not SearchContent content || change.Key.Scope != scope ||
                (query.Kind is not null && change.Key.Kind != query.Kind) || !permissions.Contains(content.Permission) ||
                !query.Filters.All(pair => content.Fields.TryGetValue(pair.Key, out string? value) && value == pair.Value))
                continue;

            if (query.Vector is SearchVector vector)
            {
                double similarity = vector.Similarity(content.Vector);
                if (similarity > 0)
                    matches.Add(new(new(change.Key, change.Revision, content.Title, similarity) { Fields = content.Fields }, content.Permission));
                continue;
            }

            int score = 0;
            foreach (string term in terms)
            {
                if (entry.Title.Any(word => query.Suggest ? word.StartsWith(term, StringComparison.OrdinalIgnoreCase)
                    : word.Equals(term, StringComparison.OrdinalIgnoreCase)))
                    score += 4;
                else if (!query.Suggest && entry.Body.Contains(term, StringComparer.OrdinalIgnoreCase))
                    score++;
                else
                {
                    score = 0;
                    break;
                }
            }

            if (score > 0)
                matches.Add(new(new(change.Key, change.Revision, content.Title, score) { Fields = content.Fields }, content.Permission));
        }

        Candidate[] ranked = matches.OrderByDescending(c => c.Hit.Score)
            .ThenBy(c => c.Hit.Key.Kind, StringComparer.Ordinal).ThenBy(c => c.Hit.Key.Id, StringComparer.Ordinal)
            .Take(256).ToArray();
        return Task.FromResult<IReadOnlyList<Candidate>>(ranked);
    }

    private sealed record Entry(SearchChange Change, string[] Title, string[] Body);
}
