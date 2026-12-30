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
- Register additional scoped INotificationSource implementations with unique names and monotonically increasing IDs per source. Leave Source null on host rows. Mark-read uses a separate high-water mark per source. Make writes idempotent because sources commit independently.
- Module pages receive a cascading WorkspaceContext. Use CrudPageBase and CrudPage for validated drafts, optional confirmed deletion and a GridProvider. Apply search to the authorized query before counting. Map allowed sort fields to GridQuery.Sort, append a unique tie-breaker and call Window with PageInfo. The maximum window is 250 rows.
- Set Workspace:Language or supply the UI culture. Arabic shell strings and direction are built in. Workspace:Translations:fr:Overview overrides a key for French. Module strings, validation and data formatting belong to the host. Workspace:Navigation:orders accepts Title, Group and Position. Configuration cannot grant permissions.
- ApplicationBoundary offers retry for rendering failures. Keep server exception handling and structured operational logging in the host.

See [the work-order module](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Samples/Craft.CSS.Showcase/Shell) and [the authenticated store](https://github.com/sandeepksharma15/Craft_V_11/blob/master/Templates/Accounts/Data/WorkspaceStore.cs).
