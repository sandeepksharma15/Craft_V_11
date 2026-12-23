# Craft.IdentityEF.Security

Optional provider-neutral integration of global ASP.NET Core Identity accounts, durable tenant
directories/memberships, refresh-session rotation and JWT revocation. Plain Craft.IdentityEF,
Craft.Authentication, Craft.MultiTenant and Craft.Data remain independently usable. No database
provider, browser UI, OIDC server or signing secret is bundled.

## Consumer setup

```csharp
public sealed class SecurityDbContext(DbContextOptions<SecurityDbContext> options)
    : CraftSecurityDbContext(options);
```

```csharp
builder.Services.AddCraftIdentitySecurity<SecurityDbContext>(
    options => options.UseSqlServer(configuration.GetConnectionString("Security")),
    options => configuration.GetSection("Authentication").Bind(options));
builder.Services.AddCraftHttpTenancy("tenant_id");
builder.Services.AddAuthentication(Craft.Authentication.ServiceCollectionExtensions.Scheme);
builder.Services.AddAuthorization();
```

Configure issuer, audience, active signing key and overlapping signing keys as in
[Craft.Authentication](../../Security/Craft.Authentication/README.md), from a secret store.
Install a database provider in the application, apply EF migrations for SecurityDbContext
before serving requests, and configure the normal ASP.NET Core Identity account policy.
Use the same middleware order and tenant entity configuration described in
[Craft.MultiTenant](../../Security/Craft.MultiTenant/README.md).

The registration includes standard IdentityCore users and roles, EF stores, a singleton
IDbContextFactory for fresh global contexts, durable JWT and refresh stores, directory and
membership services, and IIdentitySessions<KeyType>. Default user and tenant keys follow Craft's
KeyType; the generic context and registration allow independent types and custom CraftUser/Role
subclasses. Override ConfigureSecurityModel for application mappings. Do not tenant-route,
pool, share a mutable connection/context across requests, or enable provider automatic command
retries for this security context. Revocation and rotation intentionally own their transaction
and cannot participate in a caller's business DbContext/audit unit. Use a dedicated global
database (or an explicitly independent global context) and least-privileged credentials.

## Accounts and tenancy

Accounts and roles are **global**. Identity retains globally unique normalized usernames,
not duplicate per-tenant usernames; this is an explicit account model, not per-tenant Identity
stores. Tenants and Memberships are global administrative DbSets, with unique tenant identifiers,
composite user/tenant membership keys, restrictive foreign keys, IsActive and optional UTC
expiry. ExpiresAtUtcTicks is null for indefinite membership; assign an expiry using
DateTimeOffset.UtcTicks. Deactivate a membership to prevent access without deleting evidence.

Tenant identifiers are compared ordinally after relational retrieval; use canonical keys and
provider-compatible uniqueness/collations (prefer numeric or GUID keys). The access policy
verifies authenticated user ID, current active/non-deleted/unlocked account, active directory
entry and unexpired membership on **each** protected tenant request. The tenant claim merely
selects a candidate. Administrative mutations and their authorization/audit are application-owned.
This integration does not grant tenant roles/permissions, support per-tenant account usernames,
or expose directory/membership CRUD endpoints.

## Sessions

Inject IIdentitySessions<TKey>. Only call StartAsync after the application's complete account
sign-in flow has succeeded, including password/lockout/email confirmation and MFA as required.
The supplied user ID and SecurityStamp must come from the verified account, never the request
body or an expired access token. This is not a password-validation or external identity service.

```csharp
IssuedIdentitySession? session = await sessions.StartAsync(
    verifiedUser.Id, verifiedUser.SecurityStamp!, selectedTenant, cancellationToken);
IssuedIdentitySession? refreshed = await sessions.RotateAsync(
    presentedRefreshSecret, selectedTenant, cancellationToken);
await sessions.RevokeAsync(HttpContext.User, cancellationToken);
```

Only a verified principal from the host authentication pipeline may be passed to RevokeAsync.
Null means the requested session/rotation was not granted; stale account state during creation
is rejected by the store. Infrastructure failures propagate and do not authorize access. Expose
only sanitized failures, rate-limit login and refresh, require TLS, and treat both returned token
values as secrets. Never log or persist the refresh secret on the server.

A session is global to the account, with a fixed family ID and absolute refresh lifetime (default
7 days; configurable up to 90 days). A caller may select a tenant at issuance/rotation only after a
fresh directory/membership check; null means a global token with no tenant candidate. Configure
IdentitySessionOptions.TenantClaimType to match AddCraftHttpTenancy. Tenant authorization is
rechecked even for previously issued access tokens. Global endpoints must still define appropriate
authorization. No roles are automatically emitted; tenant-specific permissions are a later design.

Only SHA-256 hashes of generated 256-bit opaque refresh secrets are stored. Each successful
rotation consumes one hash and inserts a fresh one in a single transaction, holding a write lock
on the shared family row; every competing rotation/revocation uses that row. Reuse of an already
consumed secret revokes the family, including previously issued access tokens. Replacement expiry
never extends the family's deadline. A failed insert rolls back the consumption. If a response is
lost or refresh is interrupted, do not automatically replay the old token: reauthenticate.
Revocation of a single access token retains the opaque token key until expiry plus skew; the family
remains refreshable unless explicitly revoked. In durable mode all access tokens must have a
valid sid, subject, unrevoked family, active account and matching security stamp. Account security
stamp updates (e.g. UserManager.UpdateSecurityStampAsync) invalidate **all** existing sessions.
Administrative deactivation/reactivation or credential recovery should update the security stamp
to avoid re-enabling previous sessions. Access denial on lockout is deliberately checked live.

Session history is retained while a family can still be used (otherwise replay detection is
weakened). Schedule controlled cleanup with ISecurityRetention as a deployment task; no background job starts automatically.
Use one authoritative database across validating instances; no eventual-consistency replica or
cache is used for these checks.

## Optional local bearer endpoints (P1.5)

The existing AddCraftIdentitySecurity registration now also provides ISecurityLifecycle,
ISecurityRetention and named, endpoint-specific rate-limit policies. Apply a new migration
for CraftSecurityEvents before enabling the lifecycle. To expose the JSON routes explicitly:

```csharp
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseCraftMultiTenant();
app.UseAuthorization();
app.MapCraftSecurityEndpoints(); // optionally supply a different route prefix
```

Use POST /security/sign-in with userName, password, optional authenticatorCode and
tenantIdentifier; POST /security/refresh with refreshToken and optional tenantIdentifier;
POST /security/sign-out with a currently validated CraftBearer access token. The first two
return the issued session or uniform 401 ProblemDetails, with no-store caching. Logout
revokes the whole family and returns 204. The endpoints do not issue cookies, accept credentials
in URLs or authenticate via a host's unrelated cookie/demo scheme.

Password verification and authenticator codes use native ASP.NET Core Identity; accounts
must be active, not deleted, lockout-enabled and satisfy configured account confirmation.
When TwoFactorEnabled is set, an authenticator code is mandatory in the same request; no
partial session is issued. Incorrect or missing factors after password verification count
toward lockout. MFA enrollment, recovery codes, email/SMS MFA and account administration are
application-owned; update security stamps after credential/MFA changes. Native TOTP has a
short replay window; this is not a phishing-resistant MFA or OAuth/OIDC authorization server.
Uniform HTTP errors do not guarantee identical password verification timings.

By default the sign-in and refresh policies allow 10 and 30 attempts per minute respectively
per connection IP, per process, without queuing. Forwarded headers are never parsed here;
configure trusted proxy forwarding before routing. Use a shared gateway/distributed limiter
for multi-instance deployments, enforce HTTPS and a small request-body limit at the host/proxy,
exclude credential bodies and tokens from request logging, and configure safe exception handling.
An 8 KiB endpoint request-size metadata limit is included where supported by the host.
No rate-limit state is persisted; Identity lockout counts are stored in the global database.

SecurityEvents records durable success/denial/logout outcomes in the global context, with
UTC ticks and a verified family ID where known. It does not store credentials, raw tokens,
MFA codes, attempted usernames or IP addresses. Event writes are separate from session
transactions; a failed audit write prevents delivery of a successful token response but
does not undo an already committed rotation or revocation. Rate-limited requests do not
reach the audit writer. Hosts own audit access, retention and operational alerting.

Call ISecurityRetention.CleanAsync(batchSize: 500) from a trusted scheduled task, repeating
as needed. Each call deletes at most the chosen number (1–1000) of expired families (and
their dependent token hashes) and expired access revocation entries, with one hour of
additional retention for clock differences. Unexpired revoked families remain intact.
Audit events are not deleted by this routine. No maintenance HTTP endpoint is exposed.

## Verification and deployment

The focused xUnit v3 suite exercises durable storage across independent service providers,
concurrent refresh, rollback on duplicate replacement, account/tenant status and expiry, direct
and ASP.NET bearer validation, single-token revocation and family logout. The reference Catalog
uses a separate security migration/database and a real bearer validation path in TestServer.

Use .NET SDK 11.0.101/runtime and ASP.NET Core 11.0.1 or later supported security patches.
Microsoft.Identity-related packages and Microsoft.Bcl.Cryptography were updated to the 11.0.1
security fixes. Deployments must also update installed/shared and self-contained runtimes; a
NuGet package bump alone does not patch a deployed runtime. No advisory suppression is used.
