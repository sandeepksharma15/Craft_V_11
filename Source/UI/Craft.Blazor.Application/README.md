# Craft.Blazor.Application

Build an interactive Blazor workspace using Craft.CSS. The library supplies navigation, a command palette, dashboard, settings, notifications, permission-aware actions and a grid editor. Hosts provide their own data and authorization.

Reference this package, load Craft.CSS and `_content/Craft.Blazor.Application/workspace.css`, and import `Craft.Blazor.Application`. Register the store and pages once in the host.

```csharp
builder.Services.AddCraftApplication<MyStore>(app => app
    .AddModule<OrdersModule>()
    .AddLink("reports", "Work", "Reports", "reports", permission: "reports.read"));

public sealed class OrdersModule : IApplicationModule
{
    public void Register(Craft.Blazor.Application.ApplicationBuilder app)
        => app.AddPage<Orders>("orders", "Work", "Orders", "tickets", "orders.read");
}
```

Use `@layout Craft.Blazor.Application.ApplicationLayout` and render `<WorkspaceShell Section="@View" Order="@RecordId" />` in an interactive page. Bind View and RecordId with SupplyParameterFromQuery to `view` and `order`. Demo mode keeps navigation local. HeaderActions, Overview and Account accept host content. Set IntakeLabel to show an optional intake switch.

## Host responsibilities

- Implement IWorkspaceStore. Return null when access is denied. Supply authorized metrics, links, account appearance, settings, permissions and inbox rows. Recheck identity, scope, permissions and revision on writes. Menu and toolbar filtering only affect presentation.
- For large inboxes implement IPagedInboxStore. Fill WorkspaceSnapshot.Window with the latest local ID, full local unread count and an exclusive cursor for the next older page. Return a null cursor on the last page. MarkRead applies through the captured latest ID, including older pages. Scope both reads and updates to the authenticated owner. Plain IWorkspaceStore implementations retain their existing behavior.
- Register additional scoped INotificationSource implementations with unique names and monotonically increasing IDs per source. Leave Source null on host rows. Mark-read uses a separate high-water mark per source. Make writes idempotent because sources commit independently.
- Module pages receive a cascading WorkspaceContext. Use CrudPageBase and CrudPage for validated drafts, optional confirmed deletion and a GridProvider. Apply search to the authorized query before counting. Map allowed sort fields to GridQuery.Sort, append a unique tie-breaker and call Window with PageInfo. The maximum window is 250 rows.
- See [regional settings](#regional-settings) for workspace language, direction and formatting. Workspace:Navigation:orders accepts Title, Group and Position. Configuration cannot grant permissions.
- ApplicationBoundary offers retry for rendering failures. Keep server exception handling and structured operational logging in the host.

See [the work-order module](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Samples/Craft.CSS.Showcase/Shell) and [the authenticated store](https://github.com/sandeepksharma15/Craft_V_11/blob/master/Templates/Accounts/Data/WorkspaceStore.cs).

## Productivity features

The [work-order page](https://github.com/sandeepksharma15/Craft_V_11/blob/master/Samples/Craft.CSS.Showcase/Shell/OrderBook.razor) is the reference for all five starters. Use a dedicated writable draft DTO. When CrudPage has no Fields template it uses AutoFields. Only public, writable properties explicitly marked for generation are included. For example, this draft generates a validated textbox and a select.

```csharp
public sealed class TicketDraft
{
    [Display(AutoGenerateField = true, Order = 1), Required, StringLength(100)]
    public string? Subject { get; set; }

    [Display(AutoGenerateField = true, Order = 2), Required, AllowedValues("Open", "Closed")]
    public string State { get; set; } = "Open";
}
```

The generator supports strings, multiline strings, string choices, bool, int, long, decimal, double, DateOnly and DateTime. Dates and numbers may be nullable. Use a custom Fields template for other types, sensitive input or custom controls. DateTime uses a date input. Generated fields rely on runtime reflection. Preserve the model metadata if trimming. Server validation is still required.

| CrudPage option | Behavior |
| --- | --- |
| Details and Edit | Display a record from the grid or lookup. Edit opens a draft. |
| Lookup and LookupLabel | Search asynchronously after 250 ms. Cancel superseded queries. Return up to ten authorized matches from the host. |
| Batch and BatchLabel | Take a snapshot of selected keys, then ask for confirmation. Include a concurrency token in each key. Recheck the entire batch in a transaction. |
| ViewScope | Enable up to ten named browser views including Default. Use a stable opaque account, tenant and grid identifier. Layouts store column keys, widths, ordering, frozen columns, sort and page size. Search text and rows stay out of view storage. |
| DraftKey | Enable navigation protection and protected session storage in Interactive Server. Use a key unique to the account, tenant, module, record and revision. Reopen the same editor to restore the draft. |

Draft recovery serializes the entire draft, including fields outside AutoFields. Never include credentials, authorization state or sensitive data. Keep revisions and owner IDs on the server. Use a common Data Protection key ring for replicated hosts. One guarded editor can be active per circuit. A successful EditorChange or explicit cancel clears recovery. An interrupted write may leave the previous snapshot. Browser restrictions, lost keys, closing the tab or moving to another revision can prevent recovery.

Register commands in the same module as your pages. The workspace adds permitted commands to the header and palette. Shortcuts ignore editable controls. The host must independently authorize each WorkspaceChange.

```csharp
app.AddCommand(new WorkspaceCommand("Toggle density", "Alt+Shift+d",
    data => new SaveAppearance(data.Appearance with { Compact = !data.Appearance.Compact }),
    "workspace.use", "compact layout"));
```

## Regional settings

AddCraftApplication registers WorkspaceDefaults and ApplicationText per scope. In an interactive server app each circuit has its own culture. Configure the UI host in appsettings.json.

```json
{
  "Workspace": {
    "Name": "Service desk",
    "Announcement": "Welcome",
    "Intake": true,
    "Language": "en-US",
    "SupportedCultures": ["en-US", "fr-FR", "ar-EG"],
    "Translations": {
      "fr": { "Category": "Catégorie", "UnitPrice": "Prix unitaire" },
      "fr-FR": { "Overview": "Accueil" }
    }
  }
}
```

- CreateSettings(fallbackName) supplies typed initial values for a workspace without a saved settings row. Persisted name, announcement and intake take precedence after the first save. Names are limited to 50 characters and announcements to 180.
- The account language overrides the workspace language. Null means inherit. The workspace inherits Workspace:Language or the circuit’s initial UI culture. SupportedCultures controls the selectable overrides (1–64 installed cultures). Removed choices fall through to the next level. Invalid configuration fails when the scope resolves WorkspaceDefaults. Deploy with globalization data.
- The shell tries an exact translation, then parent cultures, built-in French or Arabic and finally the English key. Add translations for your module, including display names from annotations. User content is never translated automatically.
- Implement IWorkspaceStore using a trusted scope and account. Validate Language with WorkspaceDefaults.Allows before saving. Authorize workspace settings changes separately and compare Revision. Store nullable Language on both Appearance and WorkspaceSettings. Apply the snapshot with ApplicationText.Apply when using the services without WorkspaceShell.
- Inject ApplicationText as Text. Use Text["Overview"], Text.Display(date), Text.Format(amount, "N2") and Culture="Text.Culture" on CraftGridColumn. The workspace sets lang and dir on its own container. This does not mutate CurrentCulture, convert currencies or time zones, or change JSON and database representations. Translate business rules, validation and pages outside the shell separately.
