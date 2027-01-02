# Craft.AI

Use Microsoft.Extensions.AI IChatClient and optional IEmbeddingGenerator implementations through an
AiSession. Keep providers, credentials, permissions and ledger configuration on the server.

```csharp
using Craft.AI;

var provider = new AiProvider(chatClient, Hosted: true, Embeddings: embeddingGenerator);
var actor = new AiActor(tenantId, accountId, permission => currentGrants.Contains(permission));
var session = new AiSession(actor, provider, sharedLedger, new AiLimits(DailyCalls: 50));
AiAnswer reply = await session.ChatAsync(question, authorizedHistory, token);
```

Construct a fresh session per trusted principal. The host owns and disposes provider clients.
Use canonical nonempty scope and subject identifiers. Supply current grants for every operation.
Mark a provider local only when its processing and any forwarding stay inside the approved boundary.
By default all providers require ai.cloud in addition to the operation permissions.

| Operation | Required grant |
| --- | --- |
| ChatAsync with up to eight previous turns | ai.chat |
| GroundAsync with up to eight preauthorized sources | ai.ground |
| StructuredAsync with JSON schema and host validation | ai.structured |
| AskWithToolAsync with one read-only function | ai.tools and the tool-specific grant |
| EmbedAsync | ai.embed |
| Document assistant | ai.documents and ai.ground |

Treat all model output as untrusted. Escape answers and source titles. Filter prompts, histories and
evidence for sensitive data before calling. Only send excerpts authorized for both the user and provider.
The source list records supplied evidence. A generated citation is not proof of factual accuracy.

```csharp
Deadline deadline = await session.StructuredAsync<Deadline>(prompt, value => value.Days is > 0 and <= 365, token);
var tool = new AiTool(AIFunctionFactory.Create(CountMyOrdersAsync, "count_orders"), "orders.read");
AiAnswer result = await session.AskWithToolAsync("How many orders do I have?", tool, token);

public sealed record Deadline(int Days);
```

The tool example uses Microsoft.Extensions.AI. Implement CountMyOrdersAsync to authorize the current
user and return only an approved count. The model receives a declaration. Craft checks the requested name,
call count and current grants before invocation. Validate every argument inside the registered function.
Never expose arbitrary execution, writes or external actions. A tool result is sent back for one final answer.
Use a provider supporting the requested format or function declarations. Reject invalid outputs.

## Budgets

Share one MemoryAiLedger for single-process development. It stores per-UTC-day aggregate calls, input
characters, failures and reported tokens in memory. It resets on restart and retains entries for the process
lifetime. Use a persistent IAiLedger with atomic reservations and a retention policy for deployed replicas.
Each provider request consumes one reservation even on provider failure. A tool exchange can use two.
Input limits cover message text and serialized tool arguments/results. MaxOutputTokens is requested from the model.
Token counts depend on provider reporting. The call budget does not enforce a currency or exact token ceiling.
Apply host timeouts, provider spend controls, audit rules and tenant rate limits separately.

Optional adapters include Craft.AI.OpenAI, Craft.AI.Search, Craft.AI.Documents and Craft.Blazor.AI.

## Production budgets

Grounding measures the encoded source JSON, instruction and question before reservation.
Unicode text can pass through without ASCII expansion where the JSON encoder allows it.
Handle AiContextTooLargeException by requesting a smaller authorized excerpt. The
RequiredCharacters and MaximumCharacters values describe message text, not provider tokens.
Use OpenAiProvider.CreateHosted for a loopback proxy that forwards to an external service.

For multiple servers copy the starter kit's Operations/PostgreSqlAiLedger.cs into the server,
reference Npgsql 11 and apply SchemaSql in a migration. Register a shared NpgsqlDataSource
and IAiLedger with PostgreSqlAiLedger. Use a writer connection outside business transactions
with Enlist=false so rollback cannot refund calls. Set the same limits on every replica.
Schedule PruneAsync with a UTC cutoff beyond your request timeout and audit retention.
Keep the memory implementation scoped to bounded demos. Reservations survive provider
failure and interrupted requests. Monitor incomplete accounting separately from cost.
