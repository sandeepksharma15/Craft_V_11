# Milestone 5 · Adaptive data grid

The V10 reference was [Craft.UiBuilders at d7fffd0](https://github.com/sandeepksharma15/Craft_V_10/tree/d7fffd0a7008d810e3c78625b0e7ec33e68249ca/1.%20Source/7.%20UI/Craft.UiBuilders/Components). UsersList, RolesList and AuditLog in Craft.AppComponents show how applications consume it.

| V10 use | V11 implementation |
| --- | --- |
| UsersList hides the key and searches multiple properties | CraftGridColumn retains PropertyExpression, Visible, Searchable and Sortable. ItemKey preserves identity across pages. |
| RolesList conditionally renders a permissions action | Conditional template columns register in markup order. ShowInCardView can suppress them on cards. |
| AuditLog supplies query filters, disables search and formats dates | CraftQueryGrid takes IHttpQueryService and a V11 query-builder action. The sample also demonstrates a cancellable custom provider. |
| CraftGrid routes columns to CraftDataGrid or CraftCardGrid | Craft.CSS adapts one semantic table using the containing width. Resizing keeps the same rendered components, selection, expansion, filters and loaded page. |
| Toolbar commands and row callbacks | The caller handles CRUD and may override CSV, Excel and PDF downloads. The sample confirms removal and changes in-memory records only. |

For [local and provider data](../Source/UI/Craft.Blazor.CSS/README.md) start with CraftGrid&lt;TEntity&gt;. For a [V11 HTTP service](../Source/UI/Craft.Blazor.CSS.Http/README.md) use CraftQueryGrid&lt;TEntity&gt;. This keeps transport out of the generic grid and MudBlazor out of both projects.

The [interactive showcase](../Samples/Craft.CSS.Showcase/GridDemo.razor) demonstrates typed conditions, removable filters, saved column visibility, page size and sort, and [document downloads](../Source/UI/Craft.Blazor.CSS.Export/README.md). The grid keeps the adaptive table and card views in sync. The host supplies a stable server order and enforces authorization and paging limits.

Try hiding Team under View settings and saving the view. Reload to check persistence, then reset it. Add Status equals False and Team contains Content, and switch between all and any. Use the audit log to compare the visible page with the full export.

## Verification

Run `dotnet test --project Tests/UI/Craft.Blazor.CSS.Tests -c Release` and start `dotnet run --project Samples/Craft.CSS.Showcase`. Open /grid on the printed address. With Playwright for Python installed, pass the origin to `python3 .github/scripts/verify-craft-grid.py`. Set CHROMIUM_PATH to use an existing Chromium binary. Supply `--axe path/to/axe.min.js` for automated table and card accessibility checks.
