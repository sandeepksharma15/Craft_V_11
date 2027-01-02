# Craft_V_11

[Run FieldDesk](Samples/Craft.FieldDesk/README.md) · A facilities maintenance app with site-scoped requests, dispatch, repair history and Excel export.

[Developer portal](docs/Developer-Portal.md) · Run the showcase and open `/docs` to explore controls, customize tokens and search the API.

[Phase K release checks](docs/Readiness.md#phase-k-release-checks) · [Start small with Craft Minimal](Templates/README.md#minimal-starter) · [Recovery exercises](Templates/Operations/README.md)

[Start a Blazor app with Visual Studio or the .NET CLI](Templates/README.md) · [Preview the layouts](Samples/Craft.CSS.Showcase/StarterGallery.razor) · [Enterprise workspace](docs/Application-Foundation.md#milestone-18--enterprise-shell)

[Enterprise Aspire starter and deployment guide](Templates/Enterprise/README.md) · Create with `dotnet new craft-enterprise -n TrailOffice` after installing the kit.

[Application foundation and hosting decisions](docs/Application-Foundation.md) · [Build your own layout](Samples/Craft.CSS.Showcase/LayoutGuide.razor)

[Production readiness review after Phase J](docs/Readiness-Review.md) · [Package inventory](docs/Package-Inventory.md)

[Deferred Data, Web and Security integrations](TODO.md)

[Architecture review and proposed V11 direction](docs/Craft-V10-Architecture-Review.md)

[V10–V11 parity matrix and roadmap](docs/Craft-V10-V11-Parity.md)

[Minimal consumer quickstart](Samples/Craft.Quickstart/README.md) · [Consumer simplicity audit](docs/Consumer-Simplicity-Audit.md)

[NuGet packaging and external consumption](docs/NuGet-Packaging.md)

[Runnable reference catalog](Samples/Craft.Catalog/README.md)

[Craft.Cache: scoped native caching](Source/Infrastructure/Craft.Cache/README.md)

[Craft.Configuration: validated native options](Source/Infrastructure/Craft.Configuration/README.md)

[Craft.Files: private streaming file storage](Source/Infrastructure/Craft.Files/README.md)

[Craft.Logging: optional Serilog and native logging](Source/Infrastructure/Craft.Logging/README.md)

[Craft.Reporting for printable, PDF and Excel reports](Source/Infrastructure/Craft.Reporting/README.md)

[Craft.Reporting.Jobs for scheduled report delivery](Source/Infrastructure/Craft.Reporting.Jobs/README.md)

[Craft.AI](Source/Infrastructure/Craft.AI/README.md) with [OpenAI-compatible endpoints](Source/Infrastructure/Craft.AI.OpenAI/README.md), [search grounding](Source/Infrastructure/Craft.AI.Search/README.md), [document assistance](Source/Infrastructure/Craft.AI.Documents/README.md) and [Blazor chat](Source/UI/Craft.Blazor.AI/README.md)

[Craft.Search.Advanced for facets, saved searches, alerts and hybrid ranking](Source/Infrastructure/Craft.Search.Advanced/README.md)

[Craft.Search](Source/Infrastructure/Craft.Search/README.md) with [PostgreSQL](Source/Infrastructure/Craft.Search.PostgreSQL/README.md), [background jobs](Source/Infrastructure/Craft.Search.Jobs/README.md), [documents](Source/Infrastructure/Craft.Search.Documents/README.md) and [Blazor controls](Source/UI/Craft.Blazor.Search/README.md)

[Craft.Documents.Management for versioned document reviews](Source/Infrastructure/Craft.Documents.Management/README.md)

[Craft.Documents.Storage for private files, holds and retention](Source/Infrastructure/Craft.Documents.Storage/README.md)

[Craft.Workflow for scoped approvals](Source/Infrastructure/Craft.Workflow/README.md)

[Craft.Workflow.Jobs for durable history, escalation and notifications](Source/Infrastructure/Craft.Workflow.Jobs/README.md)

[Craft.FeatureManagement for tenant and subscription rollouts](Source/Infrastructure/Craft.FeatureManagement/README.md)

[Craft.Idempotency for safe retries of relational writes](Source/Data/Craft.Idempotency/README.md)

[Craft.Outbox: transactional delivery foundation](Source/Data/Craft.Outbox/README.md)

[Craft.Jobs: durable background jobs](Source/Infrastructure/Craft.Jobs/README.md)

[Craft.Emails: immediate email](Source/Infrastructure/Craft.Emails/README.md) · [Durable email bridge](Source/Infrastructure/Craft.Emails.Jobs/README.md)

[Craft.Notifications: channels and preferences](Source/Infrastructure/Craft.Notifications/README.md) · [Durable inbox and delivery](Source/Infrastructure/Craft.Notifications.Jobs/README.md) · [Email adapter](Source/Infrastructure/Craft.Notifications.Emails/README.md)

[Craft.IdentityEF.Security: durable accounts, memberships and sessions](Source/Data/Craft.IdentityEF.Security/README.md)

[Craft.MultiTenant: scoped tenant resolution and database routing](Source/Security/Craft.MultiTenant/README.md)

[Craft.AspNetCore: shared MVC and minimal API integration](Source/Web/Craft.AspNetCore/README.md)

[Craft.QuerySpec: server specifications and HTTP queries](Source/Core/Craft.QuerySpec/README.md)

## Build before pushing

Install the repository's Git hooks once in each clone:

```sh
git config --local core.hooksPath .githooks
```

After that, `git push` builds the full solution in Release configuration and stops if the build fails or the .NET SDK is missing. Run `dotnet build Craft_V_11.slnx --configuration Release` at any time to check the build before pushing.

Git hooks are local to each clone and can be bypassed with `git push --no-verify`. Solution CI restores, builds and tests on Linux and Windows for pull requests targeting `master`.

## Default key type

`Directory.Build.props` defines `CraftDefaultKeyType` once for all SDK-style C# projects in this repository. It defaults to `System.Int64` (`long`) and generates the global `KeyType` alias; do not declare that alias again in project source files.

Non-generic contracts and bases use the configured type, for example `IModel : IModel<KeyType>` and `BaseEntity : BaseEntity<KeyType>`. Generic types such as `BaseEntity<Guid>` remain independent of the default.

To change the source-wide default, edit `CraftDefaultKeyType` in `Directory.Build.props`, then rebuild affected libraries and consumers. A temporary override is also supported:

```sh
dotnet build Source/Core/Craft.Domain/Craft.Domain.csproj --configuration Release -p:CraftDefaultKeyType=System.Guid
```

Use the same override for every build/test invocation in that configuration. Projects with a nearer `Directory.Build.props` must explicitly import the repository configuration. External projects do not receive this alias through a project or package reference; import equivalent shared build configuration if their own source uses `KeyType`.

Changing the default changes compiled public signatures. It cannot change an already-built NuGet package. Numeric test data and application code may need updating when switching to `Guid`; database keys, foreign keys, migrations and ID generation need a separate migration plan. The default `long` supports numeric database identity generation; a GUID requires an appropriate GUID generation strategy. .NET's `System.Guid` represents UUID values.

To use another key type without rebuilding Craft, use its generic contracts and bases instead. See [Craft.Domain key configuration](Source/Core/Craft.Domain/README.md#default-key-type).

## Run tests and coverage

All runnable test projects use xUnit v3 with native Microsoft Testing Platform (MTP). The repository requires .NET 11 (SDK 11.0.101 / runtime 11.0.1 or a later supported patch); `global.json` selects MTP for `dotnet test`. `Craft.Testing` is a shared fixture library, not a test application.

```sh
dotnet test --solution Craft_V_11.slnx --configuration Release
dotnet test --project Tests/Core/Craft.Domain.Tests/Craft.Domain.Tests.csproj --configuration Release --coverlet --results-directory artifacts/domain-coverage
```

`coverlet.MTP` provides Cobertura and OpenCover reports. Each test application copies the shared `Tests/testconfig.json` beside its executable. Coverage includes Craft libraries, auto-properties, async methods and iterators; test infrastructure and explicitly generated or excluded code are omitted. Report filenames include timestamps. CI enforces the existing exception, extension and cross-platform utility coverage gates.

The QuerySpec gate includes the core library and its repository, controller, HTTP client and test-stub integrations. See the [focused QuerySpec tests](Source/Core/Craft.QuerySpec/README.md#verification).

### Optional fine-grained authorization

[Craft.Permissions](Source/Security/Craft.Permissions/README.md) provides code-defined capabilities,
scoped roles and small versioned UI snapshots without a persistence or web dependency.
[Craft.Permissions.IdentityEF](Source/Data/Craft.Permissions.IdentityEF/README.md) adds global
relational storage and delegated administration; [Craft.Permissions.AspNetCore](Source/Web/Craft.Permissions.AspNetCore/README.md)
adds native endpoint enforcement, an opt-in controller-level CRUD convention, and administration routes. Use the optional source generator
for stable constants and a permission manifest. Native Identity role-only applications need none of these.

### Blazor

[Craft.Blazor.Primitives](Source/UI/Craft.Blazor.Primitives/README.md) provides opt-in semantic HTML primitives and a deterministic maintainer generator, independent of transport, permissions and UI vendors.

[Craft.Blazor](Source/UI/Craft.Blazor/README.md) provides optional bounded same-origin browser HTTP transport for both interactive render modes.

[Craft.Permissions.Blazor](Source/UI/Craft.Permissions.Blazor/README.md) adds a
presentation-only capability view using the existing compact snapshot. Native role-only
applications can use framework authorization without it. The Catalog TestServer
includes static SSR, Interactive Server and WebAssembly cookie/antiforgery examples.
[Craft.Blazor.Components](Source/UI/Craft.Blazor.Components/README.md) offers optional native layout, state and paging controls.
[Craft.Blazor.CSS](Source/UI/Craft.Blazor.CSS/README.md) provides a [responsive data grid](docs/Craft-Grid.md) with an optional [HTTP query adapter](Source/UI/Craft.Blazor.CSS.Http/README.md).
[Craft.Cli](Tools/Craft.Cli/README.md) generates CRUD pages from annotated entities and related modules from JSON schemas. Try Product and Inventory under Records in the showcase workspace. Run `craft generate module Inventory --inventory` in a starter to build the inventory example.
[Craft.Blazor.Application](Source/UI/Craft.Blazor.Application/README.md) adds a modular workspace, localized navigation, account settings, notification sources and reusable CRUD pages. Try it at `/shell` in the showcase.
See the [design guide and showcase](docs/Craft-Blazor-Design.md) for native CSS customization, validated forms, navigation and enterprise page patterns.
[Craft.Blazor.MudBlazor](Source/UI/Craft.Blazor.MudBlazor/README.md) adds opt-in typed query tables/cards and validated editors with explicit concurrency-aware CRUD. The primitive layer has no dependency on either project.

The Catalog also demonstrates opt-in permission-aware navigation and application-owned product CRUD, delegated tenant administration, tenant files and the authenticated notification inbox. See the sample README for deployment boundaries.
