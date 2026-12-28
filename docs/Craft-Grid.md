# Milestone 5 · Adaptive data grid

The V10 reference was [Craft.UiBuilders at d7fffd0](https://github.com/sandeepksharma15/Craft_V_10/tree/d7fffd0a7008d810e3c78625b0e7ec33e68249ca/1.%20Source/7.%20UI/Craft.UiBuilders/Components). UsersList, RolesList and AuditLog in Craft.AppComponents show how applications consume it.

| V10 use | V11 implementation |
| --- | --- |
| UsersList hides the key and searches multiple properties | CraftGridColumn retains PropertyExpression, Visible, Searchable and Sortable. ItemKey preserves identity across pages. |
| RolesList conditionally renders a permissions action | Conditional template columns register in markup order. ShowInCardView can suppress them on cards. |
| AuditLog supplies query filters, disables search and formats dates | CraftQueryGrid takes IHttpQueryService and a V11 query-builder action. The sample also demonstrates a cancellable custom provider. |
| CraftGrid routes columns to CraftDataGrid or CraftCardGrid | Craft.CSS adapts one semantic table using the containing width. Resizing keeps the same rendered components, selection, expansion, filters and loaded page. |
| Toolbar commands and row callbacks | The caller handles CRUD and exports. The sample confirms removal and changes in-memory records only. |

For [local and provider data](../Source/UI/Craft.Blazor.CSS/README.md) start with CraftGrid&lt;TEntity&gt;. For a [V11 HTTP service](../Source/UI/Craft.Blazor.CSS.Http/README.md) use CraftQueryGrid&lt;TEntity&gt;. This keeps transport out of the generic grid and MudBlazor out of both projects.

The initial milestone covers text filters, single-column interactive sorting, ordered default sorts, page selection, expandable details and virtualized rows. V10's advanced filter editor, viewport-specific card spans and automatic persistence are outside this implementation. Screens can already add typed criteria through QueryBuilder. The host must provide a stable server order and enforce authorization and limits.

## Verification

Run `dotnet test --project Tests/UI/Craft.Blazor.CSS.Tests -c Release` and start `dotnet run --project Samples/Craft.CSS.Showcase`. Open /grid on the printed address. With Playwright for Python installed, pass the origin to `python3 .github/scripts/verify-craft-grid.py`. Set CHROMIUM_PATH to use an existing Chromium binary. Supply `--axe path/to/axe.min.js` for automated table and card accessibility checks.
