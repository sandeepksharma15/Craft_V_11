using System.Text;
using Craft.Files;
using Craft.Documents.Storage;
using Craft.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Craft.Search.Documents;

public static class DocumentSearch
{
    public static SearchKey Key(string scope, Guid id, int number)
        => new(scope, "document", FormattableString.Invariant($"{id:N}/{number}"));

    /// <summary>Project one version for scope-wide readers. Supply a monotonically increasing event revision even on purge.</summary>
    public static async Task<SearchChange> LoadAsync<TContext>(DocumentStore<TContext> store, WorkflowActor reader,
        Guid id, int number, long revision, CancellationToken token = default) where TContext : DbContext
    {
        if (!reader.Can("documents.read") || string.IsNullOrWhiteSpace(reader.Id))
            throw new UnauthorizedAccessException();

        SearchKey key = Key(reader.Scope, id, number);
        IReadOnlyList<DocumentInfo> versions = await store.ListVersionsAsync(reader, id, token);
        DocumentInfo? info = versions.SingleOrDefault(item => item.Version.Number == number);
        if (info is null || info.Version.Current.State != "Approved")
            return new(key, revision, null);

        string body = info.Version.Category;
        if (Path.GetExtension(info.FileName).ToLowerInvariant() is ".md" or ".txt")
        {
            await using FileDownload file = await store.OpenAsync(reader, id, number, token);
            using StreamReader text = new(file.Content, new UTF8Encoding(false, true),
                detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            char[] buffer = new char[65536];
            int count = await text.ReadBlockAsync(buffer.AsMemory(), token);
            if (count > 0 && char.IsHighSurrogate(buffer[count - 1]))
                count--;

            body += "\n" + new string(buffer, 0, count).Replace('\0', ' ');
        }

        return new(key, revision, new(info.Version.Title, body, "documents.read"));
    }
}
