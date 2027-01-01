# Craft.FeatureManagement

Use this optional .NET library to evaluate feature availability after authentication. It has no database, framework or service dependencies. Supply the permission result and immutable identifiers from trusted server state.

```csharp
var catalog = new FeatureCatalog([
    new FeatureRule("orders.batch", Percentage: 50, Plans: ["pro", "enterprise"])
]);
var subject = new FeatureSubject(scope, accountId, subscriptionPlan);
FeatureDecision decision = catalog.Evaluate("orders.batch", subject, canEdit, tenantLimit: 25);
if (!decision.Available)
    return Results.Forbid();
```

Build one immutable catalog per policy version. Check authorization first. Re-evaluate in the server command immediately before effects. A hidden button alone cannot enforce access. Do not return internal decision reasons to unauthorized callers.

- Keys, scopes and plans use ordinal comparisons. Unknown features, absent identity, denied permissions, disabled flags, excluded scopes and missing required plans fail closed. Null lists are unrestricted. Empty lists allow nobody.
- Percentage and tenantLimit range from 0 to 100 inclusive. A null limit inherits the deployment rollout. A tenant may narrow a rollout but cannot exceed the configured ceiling. Invalid definitions fail construction and invalid overrides deny access.
- Stable cohorts use feature, scope and account in that order, encoded as BinaryWriter UTF-8 strings with length prefixes. Take the first four SHA-256 bytes as an unsigned big-endian integer modulo 100. Buckets below the effective percentage qualify. A rollout targets an approximate proportion, not an exact quota. Changing a stable identifier changes membership.
- The host owns authoritative subscription lookup, storage, audit retention and permission checks. Never accept scope, account, permission or subscription tier from client input. This package does not perform billing.

See the Craft starters for scoped work-order policies, administrative limits and stale-tab rejection.
