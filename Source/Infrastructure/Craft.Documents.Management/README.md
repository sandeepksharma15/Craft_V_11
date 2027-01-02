# Craft.Documents.Management

An optional version and approval model for .NET 11. Uses Craft.Workflow.
Craft.Documents continues to offer PDF and DOCX text extraction independently.

```csharp
var author = new WorkflowActor("demo", "Sam", p => p == "documents.write");
var reviewer = new WorkflowActor("demo", "Jo", p => p == "documents.review");
var reader = new WorkflowActor("demo", "Pat", p => p == "documents.read");
TimeSpan retention = TimeSpan.FromDays(90);
DateTimeOffset now = DateTimeOffset.UtcNow;
DocumentVersion first = DocumentVersion.Submit(author, reviewer, "Travel policy", "HR", now, retention);
DocumentVersion approved = first.Decide(reviewer, true, now.AddHours(1));
DocumentVersion updated = DocumentVersion.Submit(author, reviewer, "Travel policy", "HR",
    now.AddDays(1), retention, approved);
Console.WriteLine(approved.CanRead(reader)); // True
Console.WriteLine(updated.CanRead(reader));  // False
```

Each upload starts a distinct single-review workflow. The assigned reviewer can approve or reject with a reason.
The original author can submit another version after either decision. Version numbers start at one.
Use trusted server time, scoped actor IDs and current grants. Never deserialize client-supplied versions as trusted state.

Use DocumentPreview.ReadAsync with an authorized stream and its stored filename. It accepts UTF-8 .txt and .md,
returns up to 4,096 UTF-16 code units and signals truncation. Render Text with normal Razor escaping.
Do not render HTML or execute Markdown. Invalid UTF-8 in the decoded input raises DecoderFallbackException.
The caller owns the stream. For private file storage, concurrency and retention see Craft.Documents.Storage.
