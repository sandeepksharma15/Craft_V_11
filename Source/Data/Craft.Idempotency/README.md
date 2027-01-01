# Craft.Idempotency

Protect a relational EF Core write against duplicate delivery. This optional package only needs EF Core Relational. The host chooses a provider and establishes authorization before every call, including retries.

1. Call `model.AddOperationReceipts()` in OnModelCreating. Generate and review a migration, or call `migrationBuilder.CreateOperationReceiptsV1()` in an explicit migration. Use one receipts table in the same database as the business write.
2. Use an empty, request-scoped context without an existing transaction or an automatic retry strategy. Supply a stable GUID for each logical operation. Derive scope, actor and operation from trusted server context, including route identifiers such as the parent ID.
3. Supply deterministic bytes representing all business inputs. Preserve the serialization contract across deployments. The store hashes the key tuple and input separately. Store only an opaque result reference up to 256 characters. Treat the database as sensitive.

```csharp
var store = new IdempotencyStore(db, TimeProvider.System);
var key = new OperationKey(tenant, userId, "orders.create", requestId);
ReceiptResult result = await store.ExecuteAsync(key, payload, TimeSpan.FromDays(1), async token =>
{
    db.Add(order);
    await db.SaveChangesAsync(token);
    return order.Id.ToString();
}, cancellationToken);
```

The unique claim is saved before the callback. The claim, business changes and reference commit together. Return null to reject and roll back. Exceptions propagate. The store clears tracking after owning a transaction. The callback must preserve the transaction and tracked receipt. Keep it short. After a timeout or ambiguous commit use the same key and payload in a fresh context. Never automatically retry with a new key.

Committed and Replayed return the reference. Resolve it using current ownership and permissions. Do not recreate missing records. Conflict means the same key was used with another payload. Rejected leaves the key available. Use the same mechanism for a consumer receipt with a stable destination name and event ID when effects share the transaction. Stage external work in a transactional outbox. This cannot deduplicate effects in another database or a remote service.

Retention starts at completion and ranges from one second to 365 days. Synchronize clocks across instances. Expired keys can be reused even before cleanup. A trusted maintenance process can call PurgeExpiredAsync in batches of 1–1000. Use retention longer than the maximum retry period. The Enterprise starter demonstrates SQL Server, PostgreSQL and SQLite integration, authorization and browser draft recovery.
