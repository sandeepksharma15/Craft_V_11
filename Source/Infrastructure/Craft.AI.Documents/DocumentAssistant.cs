using Craft.Documents.Management;
using Craft.Documents.Storage;
using Craft.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Craft.AI.Documents;

/// <summary>Use a fresh actor for each call. Only readable approved versions are sent to the configured provider.</summary>
public sealed class DocumentAssistant<TContext>(AiSession session, DocumentStore<TContext> store)
    where TContext : DbContext
{
    public Task<AiAnswer> SummarizeAsync(WorkflowActor actor, Guid id, int number, CancellationToken token = default)
        => AskAsync(actor, id, number, "Summarize the document. Include key decisions, dates and actions.", token);

    public async Task<AiAnswer> AskAsync(WorkflowActor actor, Guid id, int number, string question,
        CancellationToken token = default)
    {
        session.Require("ai.documents");
        session.Require("ai.ground");
        if (actor.Scope != session.Scope || actor.Id != session.Subject)
            throw new UnauthorizedAccessException();

        IReadOnlyList<DocumentInfo> versions = await store.ListVersionsAsync(actor, id, token);
        DocumentInfo? item = versions.SingleOrDefault(version => version.Version.Number == number);
        if (item is null || item.Version.Current.State != "Approved" || !item.Version.CanRead(actor))
            throw new UnauthorizedAccessException();

        DocumentPreview preview = await store.PreviewAsync(actor, id, number, token);
        if (preview.Truncated)
            throw new InvalidDataException("Use authorized search excerpts for documents longer than the preview limit.");

        AiReference reference = new($"{id:N}/{number}", $"{item.Version.Title} (v{number})");
        session.Require("ai.documents");
        return await session.GroundAsync(question, [new(actor.Scope, reference, preview.Text)], token);
    }
}
