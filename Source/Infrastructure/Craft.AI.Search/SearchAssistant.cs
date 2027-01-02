using Craft.Search;
using Craft.Search.Advanced;

namespace Craft.AI.Search;

public sealed class AiSearchEmbedder(AiSession session, string modelVersion) : ISearchEmbedder
{
    public async ValueTask<SearchVector> EmbedAsync(string text, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelVersion);
        ReadOnlyMemory<float> vector = await session.EmbedAsync(text, token);
        return new(modelVersion, vector.ToArray());
    }
}

public sealed record SearchEvidence(SearchKey Key, long Revision, string Text);

public sealed class SearchAssistant(AiSession session, AdvancedSearch search)
{
    /// <summary>Resolve authorized source text for the exact indexed revision. Return null for unavailable records.</summary>
    public async Task<AiAnswer> AskAsync(string question, SearchPlan plan, SearchAccess access,
        Func<SearchHit, CancellationToken, Task<SearchEvidence?>> loadAsync, CancellationToken token = default)
    {
        session.Require("ai.ground");
        if (access.Scope != session.Scope)
            throw new UnauthorizedAccessException();

        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        SearchPlan bounded = plan with { Query = plan.Query with { Limit = Math.Min(plan.Query.Limit, 5) } };
        SearchPage page = await search.RunAsync(access, bounded, token);
        List<AiSource> sources = [];
        foreach (SearchHit hit in page.Hits)
        {
            SearchEvidence? evidence = await loadAsync(hit, token);
            if (evidence is null || evidence.Key != hit.Key || evidence.Revision != hit.Revision ||
                string.IsNullOrWhiteSpace(evidence.Text) ||
                !await access.CanReadAsync(hit.Key, hit.Revision, token))
                continue;

            string id = $"{hit.Key.Kind}/{hit.Key.Id}@{hit.Revision}";
            sources.Add(new(session.Scope, new(id, hit.Title), evidence.Text));
        }

        return await session.GroundAsync(question, sources, token);
    }
}
