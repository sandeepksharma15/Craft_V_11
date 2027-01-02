using System.Collections.Immutable;
using Craft.Workflow;

namespace Craft.Documents.Management;

/// <summary>Version-specific metadata and review. Supply only server-resolved actors and trusted stored history.</summary>
public sealed record DocumentVersion(int Number, string Title, string Category, DateTimeOffset RetainUntil,
    ImmutableArray<WorkflowEntry> History)
{
    private static readonly WorkflowDefinition Approval = new("document", 1, "Pending", "documents.write",
        [new("Pending", "documents.review"), new("Approved"), new("Rejected")],
        [new("Pending", "Approve", "Approved"), new("Pending", "Reject", "Rejected", true)]);

    public WorkflowEntry Current => History[^1];

    public static DocumentVersion Submit(WorkflowActor owner, WorkflowActor reviewer, string title,
        string category, DateTimeOffset now, TimeSpan retention, DocumentVersion? previous = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        if (title.Length > 200 || category.Length > 64 || retention <= TimeSpan.Zero)
            throw new ArgumentException("Use a title up to 200 characters, category up to 64 and positive retention.");

        if (previous is not null)
        {
            if (previous.Current.Scope != owner.Scope || previous.History[0].Actor != owner.Id)
                throw new UnauthorizedAccessException();
            if (previous.Current.Assignee is not null || previous.Current.At > now)
                throw new InvalidOperationException("Complete the current review before submitting another version.");
        }

        WorkflowInstance review = WorkflowInstance.Start(Approval, owner, reviewer, now);
        return new(checked((previous?.Number ?? 0) + 1), title.Trim(), category.Trim(),
            now.Add(retention), [.. review.History]);
    }

    public DocumentVersion Decide(WorkflowActor reviewer, bool approve, DateTimeOffset now, string? reason = null)
    {
        if (reason?.Length > 1000)
            throw new ArgumentException("Review comments cannot exceed 1000 characters.", nameof(reason));

        WorkflowInstance review = WorkflowInstance.Restore(Approval, History);
        WorkflowInstance result = review.Decide(reviewer, approve ? "Approve" : "Reject", now, reason: reason);
        return this with { History = [.. result.History] };
    }

    public bool CanRead(WorkflowActor actor)
        => actor.Scope == Current.Scope && !string.IsNullOrWhiteSpace(actor.Id) &&
            ((actor.Id == History[0].Actor && actor.Can("documents.write")) ||
             (actor.Id == Current.Assignee && actor.Can("documents.review")) ||
             (Current.State == "Approved" && actor.Can("documents.read")));
}
