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
- Set Workspace:Language or supply the UI culture. Arabic shell strings and direction are built in. Workspace:Translations:fr:Overview overrides a key for French. Module strings, validation and data formatting belong to the host. Workspace:Navigation:orders accepts Title, Group and Position. Configuration cannot grant permissions.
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
