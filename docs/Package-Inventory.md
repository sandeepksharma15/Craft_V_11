# Craft V11 package inventory after Phase J

[Read the review](Readiness-Review.md) · [Packaging guide](NuGet-Packaging.md)

Snapshot of the 64 local `11.0.0-preview.28.12` packages reviewed at `4704e59`. Each package links to its README.

* **Requires** lists direct Craft dependencies from the packed NuGet manifests. **Total** counts all distinct direct and transitive Craft dependencies, excluding the package itself.
* **Used by** counts other packages with a direct dependency. **External** counts distinct direct non-Craft NuGet dependencies. Framework references and dependencies of external packages are excluded.
* **Tests** counts projects named `*.Tests.csproj` under `Tests` that directly reference the source project. A zero can still have integration or browser coverage. Counts measure coupling, not coverage or runtime cost.

## Core (6)

| Package | Requires | Total | Used by | External | Tests |
|---|---|---:|---:|---:|---:|
| [Craft.Core](../Source/Core/Craft.Core/README.md) | — | 0 | 12 | 0 | 1 |
| [Craft.Domain](../Source/Core/Craft.Domain/README.md) | Craft.Extensions | 1 | 3 | 0 | 1 |
| [Craft.Expressions](../Source/Core/Craft.Expressions/README.md) | — | 0 | 1 | 0 | 1 |
| [Craft.Extensions](../Source/Core/Craft.Extensions/README.md) | — | 0 | 1 | 0 | 1 |
| [Craft.QuerySpec](../Source/Core/Craft.QuerySpec/README.md) | Craft.Core | 1 | 2 | 0 | 0 |
| [Craft.Utilities](../Source/Core/Craft.Utilities/README.md) | — | 0 | 1 | 0 | 1 |

## Data (8)

| Package | Requires | Total | Used by | External | Tests |
|---|---|---:|---:|---:|---:|
| [Craft.Data](../Source/Data/Craft.Data/README.md) | Craft.Domain | 2 | 5 | 1 | 0 |
| [Craft.Data.Extensions](../Source/Data/Craft.Data.Extensions/README.md) | Craft.Expressions | 1 | 0 | 1 | 1 |
| [Craft.Idempotency](../Source/Data/Craft.Idempotency/README.md) | — | 0 | 0 | 1 | 1 |
| [Craft.IdentityEF](../Source/Data/Craft.IdentityEF/README.md) | Craft.Data, Craft.Identity | 4 | 1 | 1 | 1 |
| [Craft.IdentityEF.Security](../Source/Data/Craft.IdentityEF.Security/README.md) | Craft.Authentication, Craft.IdentityEF, Craft.MultiTenant | 9 | 1 | 0 | 1 |
| [Craft.Outbox](../Source/Data/Craft.Outbox/README.md) | Craft.Core, Craft.Data | 4 | 1 | 0 | 1 |
| [Craft.Permissions.IdentityEF](../Source/Data/Craft.Permissions.IdentityEF/README.md) | Craft.IdentityEF.Security, Craft.Permissions | 11 | 0 | 0 | 1 |
| [Craft.Repositories](../Source/Data/Craft.Repositories/README.md) | Craft.Data, Craft.QuerySpec | 5 | 1 | 0 | 0 |

## Infrastructure (27)

| Package | Requires | Total | Used by | External | Tests |
|---|---|---:|---:|---:|---:|
| [Craft.AI](../Source/Infrastructure/Craft.AI/README.md) | — | 0 | 4 | 1 | 0 |
| [Craft.AI.Documents](../Source/Infrastructure/Craft.AI.Documents/README.md) | Craft.AI, Craft.Documents.Storage | 6 | 0 | 0 | 1 |
| [Craft.AI.OpenAI](../Source/Infrastructure/Craft.AI.OpenAI/README.md) | Craft.AI | 1 | 0 | 1 | 1 |
| [Craft.AI.Search](../Source/Infrastructure/Craft.AI.Search/README.md) | Craft.AI, Craft.Search.Advanced | 3 | 0 | 0 | 1 |
| [Craft.Cache](../Source/Infrastructure/Craft.Cache/README.md) | Craft.Core | 1 | 0 | 1 | 1 |
| [Craft.Configuration](../Source/Infrastructure/Craft.Configuration/README.md) | — | 0 | 0 | 2 | 1 |
| [Craft.Documents](../Source/Infrastructure/Craft.Documents/README.md) | — | 0 | 0 | 3 | 1 |
| [Craft.Documents.Management](../Source/Infrastructure/Craft.Documents.Management/README.md) | Craft.Workflow | 1 | 1 | 0 | 0 |
| [Craft.Documents.Storage](../Source/Infrastructure/Craft.Documents.Storage/README.md) | Craft.Documents.Management, Craft.Files | 4 | 2 | 1 | 1 |
| [Craft.Emails](../Source/Infrastructure/Craft.Emails/README.md) | Craft.Core | 1 | 3 | 2 | 1 |
| [Craft.Emails.Jobs](../Source/Infrastructure/Craft.Emails.Jobs/README.md) | Craft.Emails, Craft.Jobs | 9 | 0 | 0 | 1 |
| [Craft.FeatureManagement](../Source/Infrastructure/Craft.FeatureManagement/README.md) | — | 0 | 0 | 0 | 1 |
| [Craft.Files](../Source/Infrastructure/Craft.Files/README.md) | Craft.Core | 1 | 1 | 0 | 1 |
| [Craft.Jobs](../Source/Infrastructure/Craft.Jobs/README.md) | Craft.MultiTenant, Craft.Outbox | 7 | 5 | 0 | 1 |
| [Craft.Logging](../Source/Infrastructure/Craft.Logging/README.md) | — | 0 | 0 | 2 | 1 |
| [Craft.Notifications](../Source/Infrastructure/Craft.Notifications/README.md) | Craft.Core | 1 | 2 | 0 | 0 |
| [Craft.Notifications.Emails](../Source/Infrastructure/Craft.Notifications.Emails/README.md) | Craft.Emails, Craft.Notifications | 3 | 0 | 0 | 1 |
| [Craft.Notifications.Jobs](../Source/Infrastructure/Craft.Notifications.Jobs/README.md) | Craft.Jobs, Craft.Notifications | 9 | 1 | 0 | 1 |
| [Craft.Reporting](../Source/Infrastructure/Craft.Reporting/README.md) | — | 0 | 2 | 2 | 0 |
| [Craft.Reporting.Jobs](../Source/Infrastructure/Craft.Reporting.Jobs/README.md) | Craft.Emails, Craft.Jobs, Craft.Reporting | 10 | 0 | 0 | 1 |
| [Craft.Search](../Source/Infrastructure/Craft.Search/README.md) | — | 0 | 5 | 0 | 0 |
| [Craft.Search.Advanced](../Source/Infrastructure/Craft.Search.Advanced/README.md) | Craft.Search | 1 | 4 | 0 | 0 |
| [Craft.Search.Documents](../Source/Infrastructure/Craft.Search.Documents/README.md) | Craft.Documents.Storage, Craft.Search | 6 | 0 | 0 | 1 |
| [Craft.Search.Jobs](../Source/Infrastructure/Craft.Search.Jobs/README.md) | Craft.Jobs, Craft.Search, Craft.Search.Advanced | 10 | 0 | 0 | 1 |
| [Craft.Search.PostgreSQL](../Source/Infrastructure/Craft.Search.PostgreSQL/README.md) | Craft.Search, Craft.Search.Advanced | 2 | 0 | 1 | 1 |
| [Craft.Workflow](../Source/Infrastructure/Craft.Workflow/README.md) | — | 0 | 2 | 0 | 0 |
| [Craft.Workflow.Jobs](../Source/Infrastructure/Craft.Workflow.Jobs/README.md) | Craft.Jobs, Craft.Notifications.Jobs, Craft.Workflow | 11 | 0 | 0 | 1 |

## Security (7)

| Package | Requires | Total | Used by | External | Tests |
|---|---|---:|---:|---:|---:|
| [Craft.Auditing](../Source/Security/Craft.Auditing/README.md) | Craft.Data | 3 | 0 | 1 | 6 |
| [Craft.Authentication](../Source/Security/Craft.Authentication/README.md) | Craft.Core | 1 | 1 | 3 | 1 |
| [Craft.CryptKey](../Source/Security/Craft.CryptKey/README.md) | — | 0 | 0 | 1 | 1 |
| [Craft.Identity](../Source/Security/Craft.Identity/README.md) | Craft.Domain | 2 | 1 | 1 | 1 |
| [Craft.MultiTenant](../Source/Security/Craft.MultiTenant/README.md) | Craft.AspNetCore, Craft.Core, Craft.Data | 5 | 2 | 0 | 7 |
| [Craft.Permissions](../Source/Security/Craft.Permissions/README.md) | Craft.Core | 1 | 3 | 0 | 0 |
| [Craft.Permissions.Generators](../Source/Security/Craft.Permissions.Generators/README.md) | — | 0 | 0 | 0 | 1 |

## UI (12)

| Package | Requires | Total | Used by | External | Tests |
|---|---|---:|---:|---:|---:|
| [Craft.Blazor](../Source/UI/Craft.Blazor/README.md) | — | 0 | 0 | 1 | 0 |
| [Craft.Blazor.AI](../Source/UI/Craft.Blazor.AI/README.md) | Craft.AI, Craft.Blazor.CSS | 6 | 0 | 1 | 0 |
| [Craft.Blazor.Application](../Source/UI/Craft.Blazor.Application/README.md) | Craft.Blazor.CSS | 5 | 0 | 0 | 1 |
| [Craft.Blazor.CSS](../Source/UI/Craft.Blazor.CSS/README.md) | Craft.Blazor.Components, Craft.CSS, Craft.Utilities | 4 | 5 | 1 | 0 |
| [Craft.Blazor.CSS.Export](../Source/UI/Craft.Blazor.CSS.Export/README.md) | Craft.Blazor.CSS, Craft.Reporting | 6 | 0 | 0 | 1 |
| [Craft.Blazor.CSS.Http](../Source/UI/Craft.Blazor.CSS.Http/README.md) | Craft.Blazor.CSS, Craft.HttpServices | 7 | 0 | 1 | 1 |
| [Craft.Blazor.Components](../Source/UI/Craft.Blazor.Components/README.md) | Craft.Core | 1 | 2 | 1 | 0 |
| [Craft.Blazor.MudBlazor](../Source/UI/Craft.Blazor.MudBlazor/README.md) | Craft.Blazor.Components, Craft.HttpServices | 4 | 0 | 3 | 1 |
| [Craft.Blazor.Primitives](../Source/UI/Craft.Blazor.Primitives/README.md) | — | 0 | 0 | 1 | 1 |
| [Craft.Blazor.Search](../Source/UI/Craft.Blazor.Search/README.md) | Craft.Blazor.CSS, Craft.Search, Craft.Search.Advanced | 7 | 0 | 1 | 0 |
| [Craft.CSS](../Source/UI/Craft.CSS/README.md) | — | 0 | 1 | 0 | 0 |
| [Craft.Permissions.Blazor](../Source/UI/Craft.Permissions.Blazor/README.md) | Craft.Permissions | 2 | 0 | 1 | 0 |

## Web (4)

| Package | Requires | Total | Used by | External | Tests |
|---|---|---:|---:|---:|---:|
| [Craft.AspNetCore](../Source/Web/Craft.AspNetCore/README.md) | Craft.Core, Craft.Domain | 3 | 3 | 0 | 1 |
| [Craft.Controllers](../Source/Web/Craft.Controllers/README.md) | Craft.AspNetCore, Craft.Repositories | 7 | 0 | 1 | 3 |
| [Craft.HttpServices](../Source/Web/Craft.HttpServices/README.md) | Craft.Core, Craft.QuerySpec | 2 | 2 | 2 | 2 |
| [Craft.Permissions.AspNetCore](../Source/Web/Craft.Permissions.AspNetCore/README.md) | Craft.AspNetCore, Craft.Permissions | 5 | 0 | 0 | 0 |
