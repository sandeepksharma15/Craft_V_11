# CraftStarter

## Build and run

Use .NET 11 and a trusted local HTTPS development certificate. Open CraftStarter.slnx in Visual Studio with AppHost as startup project, or run these commands.

```sh
dotnet build
dotnet run --project Tests
dotnet run --project AppHost
```

Open the dashboard's UI endpoint. Register, follow the confirmation link from UI/App_Data/mail, sign in and open **Workspace → Records → Asset**. Save a name, category and price. Reload and search by category. Sign in with a second account to verify isolation. In Development, open /docs/guides and select Enterprise for a walkthrough.

## Where code lives

| Project | Responsibility |
| --- | --- |
| Domain | BusinessRecord invariants, revision and integer cents storage, module keys |
| Contracts | Transport records, validated editor drafts and catalog types. No EF Core or UI dependencies |
| Application | Use cases, owner context, repository interfaces and projection into DTOs |
| Infrastructure | EF Core providers, migration, account and tenant predicates, paging and optimistic concurrency |
| Api | Validates signed permissions, derives owner from claims and maps HTTP results |
| UI | Interactive Server, Craft.CSS, Identity and typed clients. References Contracts and ServiceDefaults |
| ServiceDefaults | Discovery, health checks, and OTLP tracing and metrics via OTEL_EXPORTER_OTLP_ENDPOINT |
| AppHost | Local service references, ephemeral credentials and API readiness |
| Tests | Executable database integration checks. A failed check exits with a nonzero status |

Accounts, preferences and sample work orders stay in the UI database. Asset and new module records live in a separate API database. The service catalog remains an in-memory example. Do not use UI database queries to join across services.

## Add a module

Install Craft.Cli from the same starter kit. From the solution directory run

```sh
craft generate module Supplier --dry-run
craft generate module Supplier
dotnet build
dotnet run --project AppHost
```

Open /workspace?view=supplier. The CLI creates eight files under Modules/Supplier across six projects. The API discovers endpoint classes and the UI discovers StarterModule classes. Review the new permissions in UI/Administration/AccessPolicy.cs before deployment. Members and administrators can manage their own records. Auditors can only read their own records.

Without an entity file the CLI uses Name, Category, UnitPrice and Active with the shared Records table. The UI module directory also holds .craft-files, a manifest of generated files across the solution. Commit this file. Use Identity or Aspire for --inventory, --schema or --templates.

## Purchase orders and lines

Open **Workspace → PurchaseOrder**, save a reference and vendor, then search for the reference using the lookup. Open the order and add an OrderLine. Try quantity 2 and price 30000. The line total exceeds the 50,000 limit. Change the price to 25 and save. Reload and search again. Delete lines before deleting the order. Each save commits independently.

The starter includes both input models in Domain/Purchasing. The CLI generates this module when building the template. Use the following command from the solution directory to preview a refresh.

```sh
craft generate module PurchaseOrder --entity Domain/Purchasing/PurchaseOrder.cs --detail Domain/Purchasing/OrderLine.cs --regenerate --dry-run
```

For a new module, copy the two models into Domain, change their class names and filenames to Invoice and InvoiceLine, then run

```sh
craft generate module Invoice --entity Domain/Invoice.cs --detail Domain/InvoiceLine.cs --dry-run
craft generate module Invoice --entity Domain/Invoice.cs --detail Domain/InvoiceLine.cs
dotnet build
dotnet run --project AppHost
```

Omit --detail for a single entity. Use one public class per file, public get/set long Id and Revision, and Display(AutoGenerateField = true) on every business property. Include at least one string. Strings require Required and StringLength. Supported types are string, bool, int, long, decimal, DateOnly and DateTime. Scope, Account and ParentId are reserved. Each model belongs to one module. Use separate model classes for other modules.

The generated API uses /api/modules/purchaseorder and /api/modules/purchaseorder/{parentId}/details. Both routes require purchaseorder.read or purchaseorder.write according to the action. The server takes the parent from the route. The foreign key includes the account and tenant scope. An order with lines returns 409 on deletion. Queries accept search and one sortable property. Decimal values round-trip as text for portability and have no database ordering. DateTime values use a text conversion. Prefer DateOnly for calendar dates.

### Customize and regenerate

- Put shared form and API validation in a separate partial draft class. See Contracts/Purchasing/OrderLineRules.cs. Implement the generated CheckRules partial method in a separate application service file for a server-only veto.
- Run the original command with --regenerate --dry-run, then remove --dry-run to refresh clean files. You can change display labels and validation rules. An edited generated file, a missing manifest, a changed field layout or a changed migration stops regeneration. Keep custom code in separate files.
- Each typed module creates its own migration in Infrastructure. Review the migration before applying it. Table changes, renames and data transfers require a new reviewed migration. Never rewrite a deployed migration. Test upgrades on a restored copy before deployment.

## Account closure

The UI owns local work orders, preferences, inbox and Identity. The API owns business rows keyed by scope and immutable account ID. An Identity export excludes API records. Configure the UI with the policy appropriate to your deployment.

| AccountClosure__Mode | Behavior |
| --- | --- |
| Review (default, including unrecognized values) | Self-service deletion is blocked. The account stays active until an operator acts. Provide a support contact and a review process. |
| Retain | A confirmed self-service deletion removes the Identity account and dependent local data. API records remain under the original ID. Registering the same email creates no access to them. |

Before enabling Retain, document a legal basis, retention deadline, business owner and access controls. During review, verify the request and capture the immutable account ID and all affected scopes. Suspend access, revoke sessions and allow issued API credentials to expire before moving data. Check legal holds. Inventory standard and typed tables and dependent rows. Record the approved decision and verify completion separately for each store. Use a reviewed maintenance procedure for transfer, anonymization or erasure. Never assign records by email or rely on UI deletion for API erasure. If interrupted, check the current state in each store before continuing. Preserve the closure register separately and reconcile it before reopening any restored backup.

## Upgrade from Milestone 28

1. Back up both stores, generated code and manifests. Create a fresh Enterprise starter with the matching kit. Compare its API readiness handler, Contracts/Records.cs, UI/RecordClient.cs, UI/WriteResult.cs, account management pages, workspace store and tests with your app. Merge changes and choose the account policy explicitly.
2. For the receipt upgrade, merge Directory.Build.props, the local package feed, Infrastructure package references, RecordsDb, CreateOperationReceipts, Application/Records.cs and the API host and routes before regeneration. Reserve RequestKey in drafts. Update Craft.Blazor.Application and related packages together. Regenerate each clean module with the original arguments plus --regenerate --dry-run, then run without --dry-run. Resolve local edits manually and preserve existing migration files. Migrate the shared and generated client code together.
3. Verify /health/live independently of /health/ready. The latter checks applied migrations and access to Records. Verify module tables with representative reads after migration. Development runs migrations automatically. Use Production to rehearse the deployment sequence.
4. Run the API migration before deploying the coordinated client and API update. Old clients without the header receive 400. Reconcile older pending drafts manually before rollout because they have no durable key.

## Safe retries for creates

Generate one UUID per new draft and send it as the **Idempotency-Key** header on POST, including child records. For example, send `Idempotency-Key: 2517559c-361d-4224-b868-f7314d4c4fb0` with the sample Asset below. Use a fresh UUID for each intentional new record. The generated UI keeps the key in the protected tab draft. If confirmation is lost, save the unchanged draft again or restore that draft after refreshing the tab. Check the list first if the draft is missing or the retry window has passed. Updates and deletes still use revisions and lock the editor on an uncertain result.

| Repeat request within retention | API response |
| --- | --- |
| Same typed fields and key | 200 with the current record and `Idempotency-Replayed: true` |
| Same key with changed fields | 409 with `Idempotency-Conflict: true` |
| Original record removed or inaccessible to the owner | 410 without recreating it |
| Permission revoked | 403 for a valid token without write access |

The server partitions keys by scope, account, module and parent. Validation failures consume no key. The database stores a fingerprint, record reference and expiry in the write transaction. Maintain compatible draft serialization across deployments. A different key or an expired receipt permits another insert. Remote side effects need separate deduplication.

Set `Idempotency__RetentionHours` on the API to 1–8760 hours (default 24). Allow enough time for delayed retries and synchronize host clocks. Schedule `dotnet Api.dll --purge-receipts` with production settings to remove up to 500 expired receipts per invocation. Include receipt retention and cleanup in the account closure review.

## HTTP contract

GET /api/modules/asset accepts page (one-based), size (1–100), search, name, category, sort (Name, Category or Active) and descending. The result contains items and total. POST requires the Idempotency-Key header and accepts a draft such as `{"name":"Lathe","category":"Tools","unitPrice":150,"active":true}`. PUT /api/modules/asset/{id}?revision=1 replaces the draft fields. DELETE at the same URL permanently removes the record. Use the current revision on every update and delete. Treat IDs as 64-bit integers.

Read requires asset.read and writes require asset.write. The server accepts only the configured scope. Expect Problem Details for 400 invalid input, 401 missing or invalid token, 403 insufficient permission, 404 absent or unowned record and 409 stale revision or dependent records. On a conflict reload and compare before reapplying changes. After a network failure check the list before retrying a create. Writes are not automatically retried.

## Persistence and deployment

Development defaults to Api/App_Data/records.db and migrates at startup. To test another engine set Records__Provider to SqlServer or PostgreSQL and ConnectionStrings__Records to a secret connection string on AppHost. When launching services independently, supply both to the API. Use a dedicated database per deployment. Provider changes require a separate data transfer. The initial migration is hand-authored and provider-neutral. Review additional migrations for each engine and establish a provider-specific snapshot before using EF scaffolding.

Run Tests with no overrides for isolated SQLite and SQL script generation checks. For live integration set TEST_PROVIDER and TEST_CONNECTION to a disposable existing database. The checks apply migrations and write records.

1. Publish Api and UI separately. Follow [UI deployment](UI/README.md#before-deployment) for SMTP, account storage and data protection keys. Use the same optional Tenant on both hosts.
2. Supply Records__Provider and ConnectionStrings__Records to the API. Production requires explicit configuration. Use managed secrets and encrypted database connections.
3. Stop writers, back up both databases and rehearse restoration. Run `dotnet Api.dll --migrate` and `dotnet UI.dll --migrate` once from their respective publish directories with migration credentials. Use restricted runtime credentials for normal startup.
4. Keep the API internal. Check /health/live for process liveness and /health/ready for a database query. Verify anonymous access to /api/modules/asset returns 401. Sign in through the UI and save a test asset.
5. Monitor request failures and latency. Protect telemetry and redact sensitive query strings at ingress. For rollback stop writers and restore matching binaries and database backups together.

## API trust boundary

The Blazor server checks the current account and requested permission before issuing a one-minute, RS256-signed access token. It sends the token only to the named catalog client. The API checks the public key, issuer, audience, token type, expiry, permission and scope. A token can remain usable for up to 65 seconds including clock tolerance. No browser cookie or signing key is forwarded. The example uses one trusted issuer and one resource server. Use a dedicated authorization server and key rotation for a broader service ecosystem.

AppHost creates an ephemeral key pair for local development. Restarting it replaces the keys. Keep the dashboard and process environment private. See [UI administration](UI/README.md#administration) for operator commands and optional tenant configuration.

## Independent hosting

Publish Api and UI separately. Use a secure secret store to supply a base64-encoded PKCS#8 RSA private key to UI via `Catalog__SigningKey` and the matching base64-encoded DER SubjectPublicKeyInfo to Api via `Catalog__PublicKey`. Use a distinct key pair per deployment and at least 2048 bits. Configure both hosts with the same optional Tenant value. Keep private keys out of the API, source control and logs.

Set `Services__api__https__0` on the production UI to the trusted HTTPS API origin. Expose the API only behind HTTPS and restrict ingress to trusted services. Development uses loopback HTTP with `Services__api__http__0=http://localhost:5245` when running independently. Check /health/live and verify /api/services returns 401 without credentials, then sign in and verify Workspace loads the catalog.
