# Milestone 15 · Application foundation

## Decision

Keep the composition root in the app. Generate a short, readable Program.cs, a typed application options class and one local service registration extension. A developer can change or remove a feature in the generated project. A consumer who already owns an ASP.NET Core host can use the libraries individually. No central service locator, automatic assembly discovery or mandatory hosting package is needed.

## Evidence from V10

Reviewed [master at d7fffd0](https://github.com/sandeepksharma15/Craft_V_10/tree/d7fffd0), the available dev/stable and Craft_AetherHub tips, and Program.cs paths in master history. The application entry points available for review are the KeySafe console utility and the integration test host. The UI composition example is documentation. These sources do not establish how a separate deployed Blazor business application was configured.

| V10 evidence | V11 decision |
| --- | --- |
| [Craft.TestHost](https://github.com/sandeepksharma15/Craft_V_10/blob/d7fffd0/3.%20IntegrationTests/Craft.TestHost/Program.cs) registers controllers, a scoped context and repository, then selects a header tenant strategy and initializes an in-memory store. | Keep the visible order. Test headers and EnsureCreated belong to test fixtures. An authenticated tenant resolver and reviewed migrations belong to a deployed data app. |
| [Craft.Hosting](https://github.com/sandeepksharma15/Craft_V_10/tree/d7fffd0/1.%20Source/5.%20Web/Craft.Hosting) collects extension methods and references data, jobs, cache, mail, security and UI libraries together. | Preserve a single place to inspect registrations. Each feature keeps its own extension in its own package. The application selects the dependencies. |
| [UiBuilders](https://github.com/sandeepksharma15/Craft_V_10/tree/d7fffd0/1.%20Source/7.%20UI/Craft.UiBuilders) groups preferences, themes and app status. The hosting helper assumes a server key directory. | Theme and density start from typed settings and change within the circuit. Configure protected key storage per deployment. No fixed filesystem location or vendor UI requirement. |
| [KeySafe](https://github.com/sandeepksharma15/Craft_V_10/tree/d7fffd0/6.%20Apps/KeySafe) separates command processing from application operations. | Keep host configuration independent of feature state. Secret material stays outside generated files. |

## V11 composition

[QuickstartHost](../Samples/Craft.Quickstart/Hosting/QuickstartHost.cs) demonstrates minimal controllers, local mapping, SQLite and typed clients. [CatalogSession](../Samples/Craft.Catalog/CatalogSession.cs) demonstrates the larger authenticated, tenant-aware stack. Both use test infrastructure. [The interactive client](../Samples/Craft.Catalog.Interactive/Program.cs) is a separate WebAssembly composition root. This milestone targets Interactive Server and leaves the other hosts independent.

| File in a generated app | Ownership |
| --- | --- |
| [Program.cs](../Templates/App/Program.cs) | Build the host, declare HTTP middleware in order, map liveness, assets and the interactive root. |
| [Hosting/ApplicationServices.cs](../Templates/App/Hosting/ApplicationServices.cs) | Use [Craft.Configuration](../Source/Infrastructure/Craft.Configuration/README.md) for strict binding and [Craft.AspNetCore](../Source/Web/Craft.AspNetCore/README.md) for problem details and exception mapping. Register the UI and explicit scoped services. |
| [Hosting/ApplicationOptions.cs](../Templates/App/Hosting/ApplicationOptions.cs) | Required application name, initial appearance and public HTTPS port. Settings are validated on start. Restart after a deployment configuration change. |
| [MainLayout.razor](../Templates/App/MainLayout.razor) and UI/StarterFrame.razor | Own the navigation and circuit-local theme. Route content errors have a recovery path that does not display exceptions. |
| Pages and UI/RequestBoard.cs | The sample list belongs to one circuit. A reload starts a new board. Move real operations into application services with server-side policy checks. |

For additional features, start with a folder per use case under Features, containing a page, request model and application service. Keep Pages for route entry points, UI for shared presentation and Hosting for explicit composition. Introduce a separate assembly only when a dependency boundary or independent consumer requires one.

## Operating contract

- The normal ASP.NET Core configuration order applies. Set Application__Name, Application__Dark, Application__Compact and Application__HttpsPort through environment variables to override appsettings.json. Unknown Application keys and invalid values fail startup. Keep credentials in user secrets locally and a secret provider in production.
- The development profile binds localhost. In other environments use TLS, HSTS and HTTPS redirection. Configure AllowedHosts and the public HTTPS port for the deployment. Behind a proxy, configure ForwardedHeadersOptions with specific trusted proxies or networks, then run UseForwardedHeaders before HSTS and redirection. Never trust arbitrary forwarding headers.
- GET /health/live reports process liveness only. Probe it over HTTPS in production. Add a separate readiness policy for real dependencies. Do not expose stack traces or connection details in probes. Preserve the distinction between an HTTP failure and an interactive rendering failure.
- Keep antiforgery before mapped components. For authenticated apps introduce routing, rate limiting as appropriate, authentication, trusted tenant resolution, authorization, then antiforgery. Enforce access on server operations and endpoints regardless of menu visibility. Use an explicit boundary for request-only operations such as issuing cookies.
- Interactive Server scopes can last much longer than a request. Never keep an EF context in the layout or use HttpContext as durable circuit identity. Use a context per operation, tenant-aware authorization, bounded queries and concurrency checks. Run reviewed migrations separately from web startup.
- Plan for WebSockets, circuit affinity, protected shared data protection keys and reconnect behaviour before scaling out. An in-memory demo, a health endpoint and validated options do not establish production readiness. Test backup, recovery, logging redaction, access control and load with the real dependencies.

## Verification and Identity

[Template verification](../Templates/verify.py) generates and publishes all variants, checks the Visual Studio file manifests and exercises startup contracts. [The layout guide](../Samples/Craft.CSS.Showcase/LayoutGuide.razor) teaches the independent SDK-first path. The [Identity and Aspire starters](../Templates/README.md#identity-and-aspire) add the opt-in account workflows.

The authenticated UI uses the .NET 11 Individual Accounts scaffold, a Craft.IdentityEF context and Craft.Emails for production delivery. Static server rendering lets Identity issue and revoke cookies on normal HTTP responses. The workspace uses Interactive Server. Its authorization attribute protects the route. Account operations run on the server with authorization and antiforgery validation. Security stamps are checked every minute for both cookies and connected circuits.

## Milestone 17 · Administration and API authorization

Both starters use [Craft.Permissions](../Source/Security/Craft.Permissions/README.md) to define scoped capabilities. The starter uses a small [assignment directory](../Templates/Accounts/Administration/AccessDirectory.cs) on the existing Individual Accounts schema. Craft.Permissions.IdentityEF expects CraftSecurityDbContext and a separate provisioning model. Applications using that stack should keep its evaluator and authorization store authoritative.

Administration uses static rendering, server-side authorization policies and antiforgery-protected forms. Writes recheck the actor inside a SQLite transaction, compare the expected revision and append a single record defining the new state and its audit history. A deployment-only command provisions privileged roles. The [operator guide](../Templates/Accounts/README.md#administration) covers account enrollment, suspension and optional host-per-tenant operation.

The [Aspire solution](../Templates/Aspire/README.md) separates UI and API trust. The UI issues short-lived, audience-specific access tokens after a fresh permission check. The API validates these independently. The sample catalog is shared reference data. Tenant-specific data still needs server-enforced row or database isolation.

[Account checks](../Templates/verify_accounts.py) publish both starters, exercise registration, confirmation, login, antiforgery, session revocation, authenticator enrollment, recovery and logout, and check deployment configuration. They verify delegated access, stale writes, suspension, cross-scope isolation and authenticated API calls. For browser acceptance, test a passkey over HTTPS, reset a password via the development pickup directory and verify revocation from a second browser.

## Milestone 18 · Enterprise shell

Run the showcase and open [the shell](../Source/UI/Craft.Blazor.Application/WorkspaceShell.razor) at `/shell`. All six starters consume the same application package. Dashboard, Portal and Focus add a preview alongside their original layouts. Identity, Aspire and Enterprise use the shell as `/workspace`. Static Identity and administration routes retain their HTTP form and antiforgery behavior.

| Concern | Extension point |
| --- | --- |
| Navigation and search | [WorkspaceMenu](../Source/UI/Craft.Blazor.Application/WorkspaceMenu.cs) filters destinations first. Configuration can then title, group and order them. The sidebar and palette use the same results. |
| Responsive layout | [Workspace CSS](../Source/UI/Craft.Blazor.Application/wwwroot/workspace.css) uses a named container. At widths below 52rem, the menu starts closed and the grid adapts to the available space. |
| Business screens | [OrderBook](../Samples/Craft.CSS.Showcase/Shell/OrderBook.razor) uses CrudPage and a GridProvider. [WorkspaceSettingsForm](../Source/UI/Craft.Blazor.Application/WorkspaceSettingsForm.razor) is a reusable editor with an explicit save callback. |
| Data and authorization | [WorkspaceStore](../Templates/Accounts/Data/WorkspaceStore.cs) uses fresh service scopes for reads and writes. It resolves the account from server authentication and the scope from trusted deployment settings. |
| Persistence | [WorkspaceTables](../Templates/Accounts/Data/Migrations/WorkspaceTables.cs) adds personal orders, inbox and preferences plus shared settings. Order changes and inbox entries commit together. The preview uses [DemoWorkspace](../Samples/Craft.CSS.Showcase/Shell/DemoWorkspace.cs). |

To add a module, declare its capability and assign it to the appropriate roles. Check that capability on server reads and writes. Add a destination, a view and optional palette keywords. Verify the direct URL and command list with a user lacking permission. Preserve account and scope predicates on queries and optimistic concurrency on edits.

[Browser checks](../Templates/verify_shell.py) exercise packaged apps through login, navigation, creation, editing, completion, inbox, persisted appearance, configuration and mobile layout. [Host checks](../Templates/verify_accounts.py) also verify the second account sees shared settings without private records and that a second tenant has independent settings.

## Milestone 19 · Modular applications

[Craft.Blazor.Application](../Source/UI/Craft.Blazor.Application/README.md) owns the interactive layout and common workspace components. The [sample module](../Samples/Craft.CSS.Showcase/Shell/WorkOrders.cs) registers the page, maps search and sort fields, and supplies overview data. The starter host owns persistence, identity and authorization.

1. Register a store with AddCraftApplication and add modules in the callback. The application builds its menu once. Each snapshot determines which pages and actions the current account can see.
2. Implement IWorkspaceStore and return the authorized snapshot. Add scoped INotificationSource services for independent feeds. Use monotonically increasing identifiers and idempotent acknowledgements.
3. Inherit CrudPageBase for draft lifecycle. Supply CrudPage with fields, columns, a stable key and an asynchronous provider. Recheck authorization before reading or changing data. Use revision predicates when updating and deleting.
4. Configure Workspace:Language and Workspace:Translations for shell labels. Try the Arabic button in the preview. Localize module fields separately. ApplicationBoundary isolates failed pages and offers retry without exposing exception details.

The palette searches the newest 25 orders by number, subject or team. Use the grid for all orders. The authenticated query applies ownership and scope before filtering, counting, sorting and paging in SQLite. SQLite's built-in lower function only folds ASCII by default. Choose an appropriate collation or full-text index for multilingual search.

## Milestone 20 · Work-order productivity

Run the showcase at `/shell` or generate an Identity or Aspire starter for the durable version. [OrderBook](../Samples/Craft.CSS.Showcase/Shell/OrderBook.razor) composes the [application controls](../Source/UI/Craft.Blazor.Application/README.md#productivity-features). The anonymous preview resets its records on reload. Use fictional data.

1. Press Alt+Shift+D outside an input. The registered command is also in the command palette.
2. Create an order. Leave before saving, return to the editor in this tab and restore the draft. Review generated field rules on [OrderDraft](../Samples/Craft.CSS.Showcase/Shell/WorkOrders.cs).
3. Find an order by subject or team, inspect its details and edit it. The authenticated lookup runs on the authorized SQLite query.
4. Add a named view, adjust the columns under View settings and save. The view is local to the browser.
5. Select orders and confirm completion. The [authenticated store](../Templates/Accounts/Data/WorkspaceStore.cs) uses one parameterized update matching account, deployment scope, order numbers and revisions. A count mismatch rolls back all changes. The inbox summary commits with the update.

[Browser verification](../Templates/verify_shell.py) uses two tabs to create a revision conflict, verifies rollback and retries with current data.

## Milestone 21 · Module scaffolding

[Craft.Cli](../Tools/Craft.Cli/README.md) produces editable C# and Razor from an annotated entity. [Product](../Samples/Craft.CSS.Showcase/Modules/Product) is the generated reference. Open /starters for commands and /shell for the running example. All six starters include [ModuleHost](../Samples/Craft.CSS.Showcase/Modules/ModuleHost.cs), which discovers modules in the compiled UI assembly. Adding a new folder requires a rebuild.

Identity and Aspire keep module data and endpoints with the UI host's account store. [Enterprise](../Templates/Enterprise/README.md) uses separate API storage and migrations for generated records. Aspire can reference an entity from Domain. Its catalog service retains its independent authorization model. Each generated module has separate read and write capabilities. Review the grants in AccessPolicy.cs, test unauthenticated and cross-account requests and apply the generated SQLite migration before deployment.

[Integration checks](../Templates/verify_modules.py) install the kit tool, exercise dry runs and name conflicts, check the Visual Studio item template, build a custom entity, compare Product output, and test authorized HTTP requests. [Browser checks](../Templates/verify_shell.py) exercise generated fields and durable CRUD.
