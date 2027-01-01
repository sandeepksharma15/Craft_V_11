# CraftStarter accounts

## Local developer portal

Run the UI in Development and open `/docs` at the UI address. The portal includes live Razor examples,
a theme editor, setup guides, service recipes and a searchable reference for the installed Craft.Blazor.CSS assembly.
Try `/docs/reference?q=OnMouseEnter` or `/docs/design`. Download craft.config.css to the UI's wwwroot and link it
after Craft.CSS in App.razor. Review any brand.css overrides. Preview changes are temporary.

The portal uses the application's existing Blazor circuit. Its content and navigation link are gated by the Development
environment. The source is included in Portal for customization. Keep production hosts in Production.

Run the UI with `dotnet run` from this directory or use the solution's AppHost if present. Use the HTTPS address and a trusted development certificate (`dotnet dev-certs https --trust`). Register with a unique test address and a password of 12–100 characters including upper and lower case, a number and a symbol.

In Development the app migrates SQLite at startup. Open the newest **App_Data/mail** HTML file locally to confirm the address. Password reset and email changes use the same pickup directory. Protect and delete these files after use. They contain single-use credentials. Never serve App_Data or check it in. Only use Development on a trusted machine.

Sign in and open **Workspace**. In Profile, enroll a passkey on a supported device or enter the setup key manually in an authenticator and save your recovery codes safely. Sessions rotates the Identity security stamp and renews this browser. Other cookies and active circuits revalidate within one minute. Logout affects the current browser.

## Before deployment

- Keep the matching CraftPackages feed for restore. Publish this UI separately. Set an exact public hostname in AllowedHosts for confirmation links and a valid HttpsPort (default 443). Terminate HTTPS at the app or configure trusted proxies and forwarded headers before redirection and rate limiting. Avoid logging URLs, tokens or personal data at proxies and in telemetry.
- Set ConnectionStrings__Accounts to a SQLite connection string pointing to a durable, access-controlled location. Create the parent directory first. Back up the database. Run the published assembly with `--migrate` once from the deployment directory before serving traffic. Development alone migrates automatically. Plan a different provider and migrations before scaling across hosts.
- Provide Email__Host, Email__SenderAddress and, if required, Email__UserName and Email__Password through secure deployment configuration. Craft.Emails uses STARTTLS on port 587 by default. Configure Email__Port and Email__Security for your provider. Verify real delivery and monitor failures. Users can request another confirmation if delivery fails.
- Persist and protect ASP.NET Core Data Protection keys. Isolate each application, review signup policy and account recovery, test backups and configure distributed abuse controls for multi-instance hosting. The built-in account POST limit is per IP per process. Enforce access policies again on sensitive operations.
- The UI uses static server rendering for Identity forms and Interactive Server elsewhere. Keep antiforgery protection on all new form submissions. The underlying .NET 11 Individual Accounts pages are generated into Components/Account. Review SDK security updates when upgrading.

## Administration

1. Register, confirm your address and sign in. Open **Workspace** and copy the account ID. Verify the intended account with its owner before granting access.
2. From this UI directory, run the command below in another terminal with the same environment, database and optional Tenant setting. Replace ACCOUNT_ID with the ID you verified. Use the published UI assembly in place of `dotnet run --` for deployment tooling.

```sh
dotnet run -- --provision ACCOUNT_ID administrator
```

3. Reload the page. Open **Administration** to find confirmed accounts and review access history. Search for an exact ID or part of an email to narrow the first 50 matches. Searches use form posts to keep personal information out of URLs.

| Role | Access |
| --- | --- |
| member | Workspace features and catalog |
| auditor | Member access plus scoped counts and access history |
| administrator | Auditor access plus account directory and assignment of non-administrator roles |
| suspended | Profile and sign-in remain available. Workspace features and administration are denied. |

Role definitions live in Administration/AccessPolicy.cs. New confirmed accounts get member access in application mode. The server checks the current assignment, lockout and security stamp. Previously rendered information may remain visible until refresh. A command can change any confirmed account's role, including an administrator's. Restrict operator access and retain a recovery administrator. Web users cannot change their own role or manage another administrator.

The latest AccessHistory row for a scope and account is the assignment. Do not prune this table or a restriction could be lost. Restrict database write access, back it up and apply a retention policy for identifiers. The dashboard shows 50 recent assignment changes. This history does not record sign-ins, reads or other business events.

## Optional tenant isolation

Set the environment variable `Tenant=east` before starting the app and before running operator commands. Use one host per tenant with a stable lowercase code, dedicated HTTPS hostname and a trusted deployment configuration. The Aspire AppHost passes the setting to both processes. Omit it for application mode.

Identities are global. A tenant starts with no assignments. Provision the first administrator and explicitly enroll each confirmed account using the same command with role `member`. Tenant administrators can manage only enrolled accounts in their own scope. Another tenant needs its own assignment. Keep tenant codes stable and do not reuse retired codes. Do not expose an unscoped host against a tenant directory unless you intend every confirmed account to have application access.

Tenancy here scopes authorization and audit records. For tenant-specific business data, enforce isolation at the data layer as well. The sample service catalog is identical across scopes.

## Enterprise workspace

Open **Workspace** after signing in. Press Ctrl+K or ⌘+K outside text fields to find a page, order number, subject or team. Use the arrow keys and Enter to choose a result. Escape closes search. The menu collapses on small screens. Use Refresh to reload the current view.

- **Work orders** lets each account create, edit, complete, reopen and delete its own records. Select a subject to edit. A revision check prevents one tab from silently overwriting another. Refresh before retrying a conflict.
- **Notifications** records order changes in the same database transaction. The inbox shows 25 local messages at a time. Use Older messages or Newest messages to navigate. The badge includes unread messages on every page. Mark all as read includes older messages through the newest ID captured at load time. Later arrivals remain unread. This inbox does not send external mail.
- **Preferences** saves theme and density per account and scope. These settings apply to the interactive workspace. Identity forms use their own static layout.
- **Application settings** lets an administrator change the workspace name, publish an announcement and pause intake for this scope. Existing orders remain editable while intake is paused. Other sessions see changes when they refresh or navigate.
- **Administration** remains available to administrators and auditors. Its static server-rendered forms use the existing account policies.

To customize the sidebar, edit Workspace.Navigation in appsettings.json. Each entry accepts Title, Group and a numeric Position. Lower numbers come first. Supported keys are overview, orders, inbox, preferences, settings and administration. Labels cannot grant access. Keep capability checks in Administration/AccessPolicy.cs and Data/WorkspaceStore.cs when adding pages.

Apply the workspace migration with the normal migration command before deployment. Back up first. Account deletion cascades to that account's orders, notifications and preferences. Settings are shared within a scope. The command palette includes the newest 25 work orders. The grid searches subjects and teams, sorts and pages in SQLite. Set a retention policy for large inboxes. Counting unread messages still examines the account’s scoped history.

Craft.Blazor.Application provides the workspace layout, menu and editor. Register new modules in Program.cs following Components/Shell/WorkOrders.cs. Set Workspace:Language to ar-EG for Arabic shell navigation. Workspace:SupportedCultures defaults to en-US, fr-FR and ar-EG. Administrators can choose a default in Application settings. Each account can override it in Preferences or select the first option to inherit. Apply WorkspaceLanguages to the accounts database before upgrading the UI. Module labels and validation messages need their own translations.

## Work-order productivity

- Use Alt+Shift+D outside an input or search for Toggle density with Ctrl+K or ⌘+K.
- Type at least two characters in Find in My work orders. Select a result to view details or edit. The lookup returns up to ten matches.
- Add a grid view, adjust its columns, order, widths, frozen columns, page size and sorting, then use **View settings → Save view**. Choose it again on your next visit in this browser.
- Select up to 100 records, choose **Complete selected**, then confirm. If any revision changed, refresh and reselect. The entire batch must succeed.
- Leave an unfinished edit and reopen the same record and revision in this tab to restore it. Cancel discards it. Drafts use protected session storage. Browser restrictions, expired keys or closing the tab can prevent recovery.

WorkOrders.cs defines the editable fields and allowed teams. OrderBook.razor shows the reusable CrudPage and details template. The authenticated starters enforce ownership, revisions and permissions in WorkspaceStore.cs.

## Generate a module

Install Craft.Cli from the kit's Tools folder. Run `craft generate module Product --dry-run`, then `craft generate module Product` and rebuild. For an existing annotated entity add `--entity path/to/Product.cs`. The generator creates editable source under Modules and refuses to overwrite existing modules by default. Review [the CLI guide](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Tools/Craft.Cli) before deployment.

### Inventory reference application

Run `craft generate module Inventory --inventory` in the starter root and rebuild. Open Records → Inventory. Create a supplier, warehouse and category, then add products from the category's related records. Record receipts as positive quantities and issues as negative quantities. Stock totals are grouped by product and warehouse. The anonymous starters use temporary data. Identity and Aspire require the generated migration and keep each account's records private.

Use `--schema path/to/Inventory.json` instead of `--inventory` to customize the example from the kit's Tools folder. The kit also includes Tools/Templates for source overrides. Keep .craft-files under version control. See the [CLI guide](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Tools/Craft.Cli) for guarded regeneration, the API and storage limits.

### Updating a generated module

Use the matching Craft.Cli and Craft.Blazor.Application packages from this kit. Keep the generated .craft-files manifest under version control. Run the preview before writing changes.

```sh
craft generate module Inventory --inventory --regenerate --dry-run
craft generate module Inventory --inventory --regenerate
```

For a custom schema, substitute `--schema Inventory.json` for `--inventory` in both commands. New collections and optional fields are supported. Renames, removals, required additions and changes to existing fields or balance definitions need a separately planned data migration. Preserve archived records and links. Break cycles of required lookups by making at least one lookup in each cycle optional.

Inventory prompts before leaving modified forms. Cancel intentionally discards the current form. The page keeps drafts in memory and stores no recovery copy in the browser. Generated API validation responses use ProblemDetails with a stable code and field errors. On a revision conflict, refresh and reconcile the record before resubmitting.

### Inventory at scale

In Records → Inventory, filter or sort a collection, then choose Apply filters. The list fetches 20 records at a time. Browse under a related record to filter by its parent. Lookups have independent search and paging and keep selected values visible. The anonymous starters include an optional 45-category example. Their data stays in the current circuit.

Identity and Aspire start with private inventory. In Warehouse access, find your account ID. As a warehouse owner, expand Share on one warehouse, enter the recipient's account ID and choose Read or Adjust. Read shares the product catalogue (SKU and name), this warehouse and its movement history, including audit metadata. Adjust additionally permits new receipts and issues. Share the owner ID with the recipient so they can enter it under Warehouse access. Only the owner can edit, archive, restore or delegate access. Revoke removes the grant on the next operation. Archiving a warehouse also removes its grants. Application and tenant permissions still apply.

For stale edits, compare the current revision with the draft. Load current values discards draft changes. Review my changes on latest reapplies the fields you changed, including any overlapping changes. Review and save explicitly. A concurrent write can cause a new conflict.

**Upgrade from Milestone 23.** Back up SQLite, stop writers and regenerate the related module with the matching CLI. Review the new UpgradeInventoryV2.cs migration, build and run the UI host with `--migrate` before starting the new version. For Aspire, migrate the UI project. Development startup migrates automatically. Use a restored copy to rehearse first. The migration stamps existing documents, including archived records, with version 2. It adds generated columns, indexes and warehouse grants. The previous Create migration stays intact. Older writers cannot write version 2 documents. Restore the backup for an application rollback. The downgrade migration removes grants. A business schema rename still requires a separate data migration.

**API change.** The former unbounded GET now requires a table and returns items, more and labels. Update clients to use `GET /api/modules/inventory/?table=Product&page=1&size=20` and request subsequent pages while more is true. The [CLI guide](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Tools/Craft.Cli) describes the remaining endpoints.

## Milestone 25 operations

Use the matching CLI, starter and library versions from one kit. Use the .NET 11 SDK (verified on 11.0.101).
The kit includes VERSION and SHA256SUMS. From a trusted, freshly extracted kit on Linux run
`sha256sum -c SHA256SUMS` before installation. Keep a copy of each deployed kit with its deployment record.

For related modules, a failed save focuses the invalid field. After a conflict, choose Load current values to
discard the draft or Review my changes on latest to merge your changed fields. Check any unavailable relationships
and save explicitly. Open Activity history to inspect revisions and stock amounts. Anonymous examples reset with the circuit.

In Identity and Aspire, warehouse owners can review grants under Share. Choose Change or Revoke and confirm
with Update access. Administrators with directory access can find a confirmed account by email. Other owners use an
account ID. An adjustment grant also requires module write permission. GET /api/modules/inventory/grants?warehouse=ID
lists an owner's grants. GET /api/modules/inventory/history lists the caller's own activity feed including adjustments
posted by others. Both support page numbers starting at 1 with 20 results per page.

**Upgrade from Milestone 24.** Stop writers, back up the SQLite database and retain the old binaries.
Use the matching CLI to run `craft generate module Inventory --inventory --regenerate --dry-run`, review the result,
then repeat without `--dry-run`. Use the original schema for custom modules. Build and run the published UI host with
`--migrate` before serving traffic. The V3 migration adds an activity table. It leaves document format 2 unchanged.
Existing records have no retroactive history. Roll back by restoring the matching database backup and binaries.
History contains account IDs and operational metadata. It is removed when the owning account is deleted.
Configure retention and external archival separately if your deployment requires tamper-resistant records.

## Feature controls

Apply the FeatureHistory migration to the accounts database. Only workspace.configure can change rollout limits under Application settings. Choose zero to disable Create work orders or Complete in bulk. Select Inherit deployment to clear a limit. The server checks workspace.use and reads current limits in the write transaction. Refresh open tabs after changes. Intake remains an independent control.

Workspace:Features:orders.batch:Enabled and Workspace:Features:orders.create:Enabled default to true. Set Percentage between 0 and 100 under either feature. Optional Plans and Scopes arrays match Workspace:Plan and the authenticated scope. Configure the same trusted plan on every instance of this single-scope UI. See the starter guide for an example.

FeatureHistory stores the operator ID, UTC time, scope, code and nullable limit. Include it in privacy and retention reviews. Keep the latest revision for each scope and code when archiving history. Losing that row can restore broader deployment defaults.
