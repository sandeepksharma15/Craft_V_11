# Craft.AI.Documents

Use DocumentAssistant with Craft.Documents.Storage to summarize or ask about one approved text version.
Use the current trusted WorkflowActor and AiSession for the same canonical scope and subject.

```csharp
var assistant = new DocumentAssistant<AppDb>(session, store);
AiAnswer summary = await assistant.SummarizeAsync(actor, id, number, token);
AiAnswer answer = await assistant.AskAsync(actor, id, number, question, token);
```

Authorize the parent record before calling. Verify document classification allows disclosure to the
configured provider. Requires ai.documents, ai.ground, access to the approved version and ai.cloud for
hosted providers. Reads only UTF-8 text and Markdown through the store. Rejects truncated previews
over 4,096 UTF-16 code units. For larger documents, use authorized excerpts with Craft.AI.Search.
