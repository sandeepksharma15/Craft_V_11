using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;

namespace Craft.Search;

public sealed record SearchKey(string Scope, string Kind, string Id)
{
    public void Validate()
    {
        foreach (string value in new[] { Scope, Kind, Id })
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            if (value.Length > 160 || value.Contains('\0'))
                throw new ArgumentException("Search keys must be at most 160 characters without NUL.");
        }
    }
}

public sealed record SearchContent(string Title, string Body, string Permission)
{
    public SearchVector? Vector { get; init; }
    public ImmutableDictionary<string, string> Fields { get; init; } = ImmutableDictionary<string, string>.Empty;
}

/// <summary>Use a strictly increasing revision per key. Null content removes an item.</summary>
public sealed record SearchChange(SearchKey Key, long Revision, SearchContent? Content);

public sealed record SearchHit(SearchKey Key, long Revision, string Title, double Score)
{
    public ImmutableDictionary<string, string> Fields { get; init; } = ImmutableDictionary<string, string>.Empty;
}

/// <summary>Resolve grants on the server. Check current object visibility and revision before disclosing a hit.</summary>
public sealed record SearchAccess(string Scope, IReadOnlyCollection<string> Permissions,
    Func<SearchKey, long, CancellationToken, ValueTask<bool>> CanReadAsync);

public sealed record SearchQuery(string Text, string? Kind = null, int Limit = 10, bool Suggest = false)
{
    public SearchVector? Vector { get; init; }
    public ImmutableDictionary<string, string> Filters { get; init; } = ImmutableDictionary<string, string>.Empty;
}

public enum SearchSyntax { Unspecified, AllWords, WebSearch }

public interface ISearchIndex
{
    SearchSyntax Syntax => SearchSyntax.Unspecified;

    Task ApplyAsync(SearchChange change, CancellationToken token = default);
    Task<IReadOnlyList<SearchHit>> SearchAsync(SearchAccess access, SearchQuery query, CancellationToken token = default);
}

public abstract class SearchIndex : ISearchIndex
{
    public virtual SearchSyntax Syntax => SearchSyntax.Unspecified;

    protected sealed record Candidate(SearchHit Hit, string Permission);

    public Task ApplyAsync(SearchChange change, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        change.Key.Validate();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(change.Revision);
        if (change.Content is SearchContent content)
        {
            ValidateFields(content.Fields);
            ArgumentException.ThrowIfNullOrWhiteSpace(content.Title);
            ArgumentException.ThrowIfNullOrWhiteSpace(content.Permission);
            ArgumentNullException.ThrowIfNull(content.Body);
            if (content.Title.Length > 512 || content.Permission.Length > 160 ||
                Encoding.UTF8.GetByteCount(content.Body) > 262144 ||
                content.Title.Contains('\0') || content.Body.Contains('\0') || content.Permission.Contains('\0'))
                throw new ArgumentException("Invalid or oversized search content.", nameof(change));
        }

        return WriteAsync(change, token);
    }

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(SearchAccess access, SearchQuery query, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(access.Scope);
        ArgumentNullException.ThrowIfNull(access.CanReadAsync);
        ValidateFields(query.Filters);
        ArgumentNullException.ThrowIfNull(query.Text);
        if (query.Limit is < 1 or > 50 || query.Text.Length > 200 || query.Text.Contains('\0'))
            throw new ArgumentOutOfRangeException(nameof(query));

        string[] permissions = access.Permissions.Distinct(StringComparer.Ordinal).ToArray();
        string text = query.Text.Trim();
        if (permissions.Length == 0 || text.Length < 2 || !text.Any(char.IsLetterOrDigit))
            return [];

        IReadOnlyList<Candidate> candidates = await FindAsync(access.Scope, permissions, query with { Text = text }, token);
        List<SearchHit> results = [];
        foreach (Candidate candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            SearchHit hit = candidate.Hit;
            if (hit.Key.Scope == access.Scope && (query.Kind is null || query.Kind == hit.Key.Kind) &&
                permissions.Contains(candidate.Permission, StringComparer.Ordinal) &&
                await access.CanReadAsync(hit.Key, hit.Revision, token))
                results.Add(hit);
            if (results.Count == query.Limit)
                break;
        }

        return results;
    }

    private static void ValidateFields(ImmutableDictionary<string, string> fields)
    {
        if (fields.Count > 24 || fields.Any(pair => string.IsNullOrWhiteSpace(pair.Key) ||
            string.IsNullOrWhiteSpace(pair.Value) || pair.Key.Length > 64 || pair.Value.Length > 160 ||
            pair.Key.Contains('\0') || pair.Value.Contains('\0')))
            throw new ArgumentException("Use up to 24 named search fields of 64 characters and values of 160 characters.");
    }

    protected static string[] Words(string text)
        => Regex.Matches(text, @"[\p{L}\p{Nd}]+", RegexOptions.NonBacktracking)
            .Select(match => match.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    protected abstract Task WriteAsync(SearchChange change, CancellationToken token);
    protected abstract Task<IReadOnlyList<Candidate>> FindAsync(string scope, string[] permissions,
        SearchQuery query, CancellationToken token);
}
