namespace Craft.Search.Advanced;

public interface ISearchEmbedder
{
    ValueTask<SearchVector> EmbedAsync(string text, CancellationToken token);
}

/// <summary>Apply the same embedding model to indexed content and submitted queries.</summary>
public sealed class EmbeddingIndex(ISearchIndex index, ISearchEmbedder embedder) : ISearchIndex
{
    public SearchSyntax Syntax => index.Syntax;

    public async Task ApplyAsync(SearchChange change, CancellationToken token = default)
    {
        if (change.Content is SearchContent content)
        {
            SearchVector vector = await embedder.EmbedAsync($"{content.Title}\n{content.Body}", token);
            change = change with { Content = content with { Vector = vector } };
        }
        await index.ApplyAsync(change, token);
    }

    public Task<IReadOnlyList<SearchHit>> SearchAsync(SearchAccess access, SearchQuery query, CancellationToken token = default)
        => index.SearchAsync(access, query, token);
}

public sealed record SearchPage(IReadOnlyList<SearchHit> Hits, IReadOnlyList<SearchFacet> Facets,
    IReadOnlyList<string> Terms);

public sealed class AdvancedSearch(ISearchIndex index, SearchDictionary dictionary, ISearchEmbedder? embedder = null)
{
    public async Task<SearchPage> RunAsync(SearchAccess access, SearchPlan plan, CancellationToken token = default)
    {
        if (plan.Syntax != SearchSyntax.Unspecified && plan.Syntax != index.Syntax)
            throw new InvalidOperationException("Review this saved query before changing search syntax.");

        SearchQuery query = plan.Query;
        if (query.Vector is not null || query.Suggest || !Enum.IsDefined(plan.Mode) ||
            query.Text.Length > 200 || query.Limit is < 1 or > 50)
            throw new ArgumentException("Supply a submitted text query.", nameof(plan));

        string text = query.Text.Trim();
        if (text.Length < 2 || !text.Any(char.IsLetterOrDigit))
            return new([], [], []);

        IReadOnlyList<string> terms = dictionary.Expand(text, plan.Language);
        SearchQuery window = query with { Limit = 50 };
        List<SearchHit> lexical = [];
        if (plan.Mode != SearchMode.Semantic)
        {
            foreach (string variant in terms)
                lexical.AddRange(await index.SearchAsync(access, window with { Text = variant }, token));
        }

        IReadOnlyList<SearchHit> semantic = [];
        if (plan.Mode != SearchMode.Lexical)
        {
            if (embedder is null)
                throw new InvalidOperationException("Semantic search requires an embedding provider.");
            SearchVector vector = await embedder.EmbedAsync(text, token);
            semantic = await index.SearchAsync(access, window with { Vector = vector }, token);
        }

        // Original terms precede synonym alternatives. Each channel contributes once per key.
        Dictionary<SearchKey, SearchHit> combined = [];
        foreach (IEnumerable<SearchHit> channel in new[] { lexical.AsEnumerable(), semantic })
        {
            int rank = 0;
            foreach (SearchHit hit in channel.DistinctBy(item => item.Key))
            {
                double score = 1d / (60 + ++rank);
                if (combined.TryGetValue(hit.Key, out SearchHit? prior))
                {
                    if (prior.Revision > hit.Revision)
                        continue;
                    if (prior.Revision == hit.Revision)
                        score += prior.Score;
                }
                combined[hit.Key] = hit with { Score = score };
            }
        }

        SearchHit[] ranked = combined.Values.OrderByDescending(item => item.Score)
            .ThenBy(item => item.Key.Kind, StringComparer.Ordinal).ThenBy(item => item.Key.Id, StringComparer.Ordinal).ToArray();
        return new(ranked.Take(query.Limit).ToArray(), Facets.Count(ranked), terms);
    }
}
