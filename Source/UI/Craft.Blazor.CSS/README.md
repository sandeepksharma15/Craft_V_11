# Craft.Blazor.CSS

Reference this Razor library, enable static web assets and include the Craft.CSS stylesheet in the host.

```html
<link rel="stylesheet" href="_content/Craft.CSS/craft.css" />
```

Use an interactive render mode for commands. The generic grid uses the native Craft.CSS table, Craft.Utilities builders and Craft.Blazor.Components pager. The separate non-generic CraftGrid is a layout container.

## One column definition for tables and cards

```razor
@using Craft.Blazor.CSS

<CraftGrid TEntity="User" Items="_users" Title="Users" ItemKey="row => row.Id"
           Selectable @bind-SelectedKeys="_selection" InitialPageSize="25">
    <CraftGridColumn PropertyExpression="row => row.Id" Visible="false" />
    <CraftGridColumn PropertyExpression="row => row.Name" Searchable Sortable
                     CardFieldType="CardFieldType.Title" />
    <CraftGridColumn PropertyExpression="row => row.Team" Filterable Sortable />
    <CraftGridColumn Title="Permissions" ShowInCardView="false">
        <Template><a href="@($"/users/{context.Id}/permissions")">Manage @context.Name</a></Template>
    </CraftGridColumn>
</CraftGrid>

@code {
    private sealed record User(int Id, string Name, string Team);
    private readonly User[] _users = [new(1, "Alex", "Support")];
    private IReadOnlyCollection<object> _selection = [];
}
```

Use property paths rooted at the row. Supply a unique Field alias when a server field differs from its property name. Format uses the current culture. Template controls presentation while queries use the property. Columns without a property are display-only and require a title or field. Hidden columns can supply a default sort. Omit sensitive data from the client entirely.

- Search commits on change and matches any visible Searchable column. Filterable columns add independent contains filters. Search and filters combine with AND. They reset the page. The local grid matches formatted text ignoring case in the current culture.
- DefaultSort and SortOrder specify ordered defaults. Activating one sortable header replaces the default order. Use a stable tie breaker on the server.
- Use a unique, stable ItemKey, especially when rows are reloaded. Select page affects the current page. SelectedKeys persists across pages. The caller can clear stale keys after deletion or changing datasets. RowDetails is a RenderFragment of the entity. Toolbar, RowActions, EmptyContent and LoadingContent accept custom markup.
- AllowAdd, AllowView, AllowEdit, AllowDelete and AllowExport enable commands. Bind OnAdd, OnView, OnEdit and OnDelete. The host owns authorization, confirmation and persistence. An optional OnExport callback replaces the built-in downloads. Read CurrentRequest via a component reference to apply the same filters.
- InitialPageSize is read at startup. GoToPageAsync uses one-based pages. ChangePageSizeAsync resets to page one. Replace the Items collection or call RefreshAsync after in-place mutations. OnDataLoaded receives the current Page. OnLoadError receives the exception while the user sees a retry action.
- Virtualize renders a window of rows within the loaded page. Use a consistent row height, configure ItemSize and Height, and omit RowDetails. With local Items, EnablePagination="false" allows scrolling the entire set. Virtualization bounds DOM work. It does not reduce local filtering or sorting work.
- The grid adapts at 48rem of available container width. ShowCardViewOnSmallScreens="false" keeps the scrollable table. CardFieldType.Title and SubTitle promote fields. Id fields are omitted on cards by default. ShowInCardView overrides that default.

## Asynchronous provider

Use exactly one of Items or ItemsProvider. A GridProvider receives a GridRequest and CancellationToken and returns Task&lt;Page&lt;TEntity&gt;&gt;. Apply filters, sorting and bounded paging once, then return a PageInfo with the requested page, page size and total filtered count. A newer request cancels the previous one. Late responses are discarded even when a provider ignores cancellation. A shrinking dataset can cause one further request for its new last page.

See the [HTTP adapter](../Craft.Blazor.CSS.Http/README.md), [working demo](../../../Samples/Craft.CSS.Showcase/GridDemo.razor) and [V10 migration notes](../../../docs/Craft-Grid.md).

## Filter and view controls

```razor
<CraftGrid TEntity="User" Items="_users" Title="Users"
           AllowAdvancedFilters AllowColumnChooser PreferenceKey="users.v1"
           AllowExport ExportFileName="users">
    <CraftGridColumn PropertyExpression="row => row.Id" Visible="false" />
    <CraftGridColumn PropertyExpression="row => row.Name" Searchable Sortable Hideable="false" />
    <CraftGridColumn PropertyExpression="row => row.Team" Filterable />
</CraftGrid>
```

- AllowAdvancedFilters exposes Searchable and Filterable properties in the condition editor. It supports text, numeric values, GUIDs, Boolean values, enums, DateOnly, DateTime and null checks on nullable fields. Text uses the current culture for local comparisons. DateTime values use local date and time input without automatic zone conversion. Choose Match any to join conditions with OR. The default is AND. Quick search and individual text filters further restrict the result. Clear filters removes the advanced conditions.
- Custom providers receive GridRequest.Conditions and MatchAny. Apply them before paging and counting. GridCondition.Matches compares one typed field value. CraftQueryGrid translates the group into Craft.QuerySpec and retains the host's criteria.
- AllowColumnChooser exposes View settings. Visible="false" excludes a column entirely. Hideable="false" locks a visible column. At least one column stays visible. Hiding a column removes any interactive filters and sort on it. The grid retains the current page for presentation-only changes.
- Set a stable PreferenceKey to enable Save view and Reset view. The browser stores hidden column keys, the interactive sort and the page size in localStorage for this origin. Use separate non-sensitive keys for distinct screens, tenants and users sharing a browser. Search text, filter values, selections and records are never saved. Reset removes the saved view. Invalid or inaccessible storage does not block grid use.

## Downloads

AllowExport adds a CSV download. Use the optional [document writer](../Craft.Blazor.CSS.Export/README.md) for Excel and PDF. The browser module loads from `_content/Craft.Blazor.CSS/grid.js`. All matching rows, current page and selected matching rows respect the current query. Set ItemKey to a stable ID for cross-page selection, especially with remote providers.

Only visible, exportable columns are included. ExportValue supplies display text separately from the Razor template. Template-only columns are omitted unless given ExportValue. Set Exportable="false" to exclude any column. The host remains responsible for authorizing access. UI visibility is not a data access policy.

GetExportAsync returns the headers and display values without downloading. All-results and selection exports scan the matching pages without moving the grid. Providers must return complete pages with a stable order. For live data requiring a consistent snapshot, use a host-side export. The default MaxExportRows is 10,000 rows scanned, including for selected exports. Export files are buffered in memory. Use OnExport to replace the download flow with your own handler for larger requests. OnExportError receives built-in export errors.

## Enterprise pages

Place a `CraftAppShell` in a `CraftScope`. Supply brand, navigation and header actions once. Each `CraftPage` owns its heading, actions and loading, empty, ready and error content. Use `CraftDashboard` with `CraftMetric` for summaries.

`CraftMasterDetail<TItem>` accepts a list fragment and a typed detail template. Bind the selection in the parent and call `FocusDetailAsync` after rendering when moving from the list to the detail panel.

Pass a separate draft to `CraftCrudEditor<TModel>`. Supply `Fields` with bound inputs and data annotations on the draft. Providing `Review` adds a validation step before saving. Providing `OnDelete` enables a confirmation step. Save and delete callbacks can be asynchronous. Throw on failure to retain the draft and show the retry message. Use `OnError` for application logging. The parent handles cancellation and persistence.

See [TrailOperations.razor](../../../Samples/Craft.CSS.Showcase/TrailOperations.razor) for a complete page and the [design guide](../../../docs/Craft-Blazor-Design.md) for conventions and tests.

## Advanced enterprise controls

The [Team planning sample](../../../Samples/Craft.CSS.Showcase/AdvancedDemo.razor) runs at `/advanced`.

- Give `CraftTreeView<TItem>` and `CraftTreeGrid<TItem>` an in-memory hierarchy with stable unique string keys, item text and a child selector. Bind both to the same `ExpandedKeys` and `SelectedKey` to synchronize them. Arrow keys navigate the tree, Home and End jump to the edges, and Enter or Space selects. Collapsing a branch preserves its selection. The table uses native buttons and one extra cell per heading in the typed `Cells` fragment. It renders visible rows without paging or virtualization.
- In the regular data grid, enable `AllowAdvancedFilters`. Use **Between** on numeric and date columns for an inclusive range. Edit an existing condition to replace it. Custom providers should evaluate both endpoints as one condition even when matching any rule. The HTTP adapter sends an AND subgroup and the local provider uses `GridCondition.Matches`.
- Use `<CraftDateRangePicker Label="Travel" Required @bind-Start="draft.Start" @bind-End="draft.End" />` with nullable DateOnly properties. Inside EditForm, required and ordering errors participate in validation. Equal endpoints are valid. Validate the same rules on the server.
- Register `builder.Services.AddScoped<CraftNotificationService>()` and render one `<CraftNotificationHost />` in the interactive scope. Inject the service and call `Show(message, CraftTone.Success)`. Dismiss by returned ID or call `Clear()`. The five newest messages stay available until dismissed or displaced. These are transient UI messages.
- Set `Label`, `Title`, explanatory child content and `OnConfirm` on `CraftConfirmDialog`. The trigger opens a modal with initial focus on Cancel. Escape and Cancel close it without invoking the action. Use `Danger` for destructive actions and `@bind-Open` for external control.

## Grid management

See the [equipment sample](../../../Samples/Craft.CSS.Showcase/ManagementDemo.razor) at `/management`. Features are opt-in.

- **Edit a row.** Set a stable `ItemKey`, supply `CreateDraft` and bind controls inside `EditFields` to the draft. Copy any mutable nested values you edit. The grid embeds a validated CraftCrudEditor directly below the row. Persist the draft in `OnSave`. A successful callback reloads the data. Throw on failure to retain the draft and report the exception through `OnCommandError`. Cancel discards the draft. Moving the record outside the view leaves a discard action. The existing `OnEdit` button remains available when no inline fields are supplied.
- **Apply a batch command.** Enable `Selectable`, provide `ItemKey`, set `BatchLabel` and handle `OnBatch`. It receives all selected keys across pages, including records outside the current filter. Recheck permissions and concurrency for each key on the server. Success clears the submitted selection. Failure preserves it for retry. The grid provides no database transaction.
- **Arrange columns.** Enable `AllowColumnLayout`. In View settings use Earlier and Later, adjust the width slider by pointer or keyboard, and choose how many leading data columns stay visible. This mode uses pixel widths from 100 to 600, defaulting to 180. Leave enough room to see unfrozen columns. Card view ignores fixed widths and sticky positioning. Set `PreferenceKey` to include order, widths and frozen count in Save view.
- **Summarize rows.** Set `Groupable` on property columns and supply a `Summary` fragment such as `<Summary>@context.Sum(row => row.Units) units</Summary>`. Each group header receives its own members. The footer receives the loaded page, or all filtered local rows when pagination is disabled. Collapsing groups keeps their values in the totals. Grouping is unavailable with virtual rows.
- **Scroll a remote dataset.** Use `ItemsProvider`, `ItemKey`, `Virtualize`, `EnablePagination="false"` and a bounded `InitialPageSize`. Use fixed-height rows, set `Height` and tune `ItemSize` in pixels. Return consistently ordered, complete pages and the filtered count, honoring cancellation. The grid loads page one and fetches pages intersecting each requested window. Changing totals or incomplete pages trigger a retry prompt. Render server totals separately. Page selection and current-page export require pagination. Virtual rows exclude inline editors and row details.

## Input and productivity components

The [trip briefing sample](../../../Samples/Craft.CSS.Showcase/ProductivityDemo.razor) at `/productivity` combines these controls in an interactive Blazor page. Use an EditForm with DataAnnotationsValidator, model annotations and `@bind-Value` for validation. Recheck values and permissions on the server.

| Control | Usage and behavior |
| --- | --- |
| CraftMultiSelect&lt;TItem&gt; | Bind a `TItem[]` and pass `Items`. Search uses the displayed `ItemText` and preserves hidden selections. Equality follows the default comparer. `IsDisabled` locks options even when clearing. Use MinLength on a non-null array for a minimum count. |
| CraftMaskedInput | Set `Mask="AA-####"`. Each A accepts one ASCII letter, # a digit and * either. Other characters are separators. Raw and formatted text are accepted on change. Incomplete values cause parsing errors and leave the last valid value intact. Use Required on the string property to disallow empty values. |
| CraftDateTimePicker | Bind a DateTime or nullable DateTime. The native datetime-local field represents wall-clock time. Resolve a time zone in the application when converting to an instant. |
| CraftRichTextEditor | Bind a `CraftTextRun[]`. Select text and apply bold, italic, underline or clear formatting. Pasting inserts plain text. The editor accepts up to 24 KiB of UTF-8 JSON per document to fit the default server interop limit. Over-limit edits revert. |
| CraftRichText | Pass the runs via `Value` for an encoded, read-only preview. Store the text and formatting flags. No HTML parser is needed. |
| CraftFileUpload | Supply a label, a maximum byte count and an asynchronous `OpenDestination` callback returning a new writable stream per attempt. The component owns and disposes that stream. It copies one browser file in 32 KiB chunks, reports bytes written and supports cancellation and retry. |
| CraftCommandPalette | Supply a list of `CraftCommand` records with labels, EventCallbacks, optional keywords and disabled states. Search, use arrow keys and Enter, or dismiss with Escape. Create callbacks with `EventCallback.Factory.Create(this, handler)` so owner state refreshes. |
| CraftShortcutScope | Wrap buttons declaring `aria-keyshortcuts` or a palette with `Shortcut`. Default scope requires focus inside the wrapper. Use `Global` for document-wide activation. Native text entry and editable surfaces retain their own shortcuts. Use a modifier and a key, with spaces between alternatives. |

```razor
<CraftShortcutScope Global>
    <CraftCommandPalette Commands="_commands" Shortcut="Control+k Meta+k" />
    <CraftButton aria-keyshortcuts="Alt+p" OnClick="TogglePreview">Preview</CraftButton>
</CraftShortcutScope>
```

For uploads, treat client filenames, file sizes, MIME types and `Accept` as untrusted. Generate storage keys on the server, enforce quotas and inspect content before publication. Use a staging destination that cleans up partial writes on cancellation or failure. Finalize storage in `OnUploaded` after successful transfer and stream disposal. Make retries idempotent. The sample uses Stream.Null and stores nothing.

The editor and palette require interactive rendering and the packaged JavaScript modules. The CSS variables `--craft-choice-height` and `--craft-editor-height` control the maximum list height and minimum editor height.

## Dashboard and visualization

Open [Trail performance](../../../Samples/Craft.CSS.Showcase/DashboardDemo.razor) at `/dashboard`. All charts use native SVG, and their geometry uses invariant coordinates. Display values follow the current culture and optional .NET format string.

| Component | Behavior |
| --- | --- |
| CraftChart | Supply a label and ordered ChartPoint records for one series. Choose Line, Area, Bar or Donut with ChartKind. Cartesian charts include zero and accept signed data. Donuts require nonnegative values and display the empty message for a zero total. |
| CraftSparkline | Pass a sequence of decimals. Set Label for an accessible description or omit it for a decorative trend. Flat series stay centered. |
| CraftGauge | Set Min, Max, Value, Format and optional Unit. The meter exposes the actual value and range to assistive technology. |
| CraftProgress | Set a positive Max and Value between zero and Max. Omit Value for indeterminate progress. |
| CraftKpi | Display a current value with optional Previous, ComparisonLabel and Trend. Use a trend measured in the same units as the value. |
| CraftWidget | Supply a Title, Actions and content. Optional collapse preserves child state. Loading, empty, error and retry follow CraftPage conventions. |
| CraftDashboard | Use the default grid for KPI cards. Set Widgets to arrange widgets in one, two or three columns at container widths below 42rem, from 42rem and from 64rem. Wide widgets span two columns where space permits. |

Keep charts compact and aggregate large datasets before rendering. Category values are visible in the legend. Set OnSelect to turn entries into keyboard-accessible buttons. ShowTable defaults to true. The chart palette uses `--craft-chart-1` through `--craft-chart-6` and repeats for longer donut series. Adjust `--craft-chart-track`, `--craft-chart-height` and `--craft-widget-gap` in your configuration.

## Right-aligned numeric masks

```razor
<CraftNumericInput Label="Amount" Mask="#,##0.00" @bind-Value="_amount" />

@code {
    private decimal? _amount;
}
```

Bind a decimal or nullable decimal. The mask uses `0` or `#,##0` followed by an optional point and one to twelve zeroes. Culture controls the displayed separators. A mask of `0.000` gives three decimal places. Match the model's precision to the mask.

With calculator mode enabled, digits enter at the right edge. Typing 12345 into an empty field with two decimal places displays 123.45. Backspace shifts the digits back, minus toggles the sign, and selecting all replaces the amount. Digit-only paste follows the same fixed-point convention. Formatted paste uses the selected culture. The field formats locally and commits on blur or Enter. Use `Calculator="false"` for ordinary decimal entry. Parsing errors participate in EditForm validation. Use data annotations for required values and business limits.

Calculator entry needs interactive rendering and the packaged numeric.js module. CraftNumberInput remains available for native number input.

## Planning components

The [Trail planning sample](../../../Samples/Craft.CSS.Showcase/PlanningDemo.razor) at `/planning` shares one list of assignments between the calendar, editor, timeline and board. Reloading resets the sample.

- Bind `CraftCalendar` with `@bind-Value` and provide `Items` to mark booked dates. Set `Culture` and optionally `WeekStartsOn`. Arrow keys move by day or week, Home and End move within a week, and Page Up and Page Down change month. Enter or Space selects the focused day.
- Use `CraftScheduleItem` for all-day events with stable IDs. Both `DateOnly` endpoints are inclusive. An event ending Friday conflicts with another starting Friday. Use separate time and zone data for timed appointments.
- Pass `InitialDate` to create an event or `Item` to edit one in `CraftScheduleEditor`. Supply `BlockedRanges` for conflict checks. Editing excludes the current ID. Handle `OnSave` and `OnDelete` to update application state. Recheck conflicts, permissions and concurrency on the server when persisting changes.
- Use `CraftTimeline` to display events in chronological order. Set `SelectedDate` to highlight matching entries and handle `OnSelect` to open them for editing.
- Give `CraftKanban<TItem>` stable item and column keys. Handle `OnMove` to update the item's column in your data. The card selector supports keyboard and touch. It shares column limits and `CanMove` rules with drag and drop. For custom layouts, wrap `CraftDragItem` and `CraftDropZone` in the same `CraftDragScope<TItem>` and provide an equivalent keyboard action.
- Bind `CraftSplitPanel` with `@bind-Size` for the first pane's percentage. Set `Min` and `Max` to constrain resizing. Drag the separator or focus it and use Left and Right, with Shift for larger steps. Home and End jump to the limits. The panes stack in narrow containers.

## Resource scheduling

The [crew scheduler](../../../Samples/Craft.CSS.Showcase/SchedulerDemo.razor) at `/scheduler` demonstrates timed appointments and a project Gantt chart.

```razor
<CraftScheduler Resources="_crews" @bind-Items="_bookings" InitialView="SchedulerView.Week" />
<CraftGantt Items="_tasks" Dependencies="_dependencies" />
```

- Supply a nonempty list of `CraftResource` records with unique IDs, a time zone, one same-day opening interval, working weekdays and local holiday dates. Switching resources displays that crew's local clock. Week view begins on Monday. Select a day heading to open day view.
- Bind an `IReadOnlyList<CraftAppointment>` with stable, globally unique IDs. Each start is inclusive and each end is exclusive, so consecutive bookings can share a boundary. Store the offsets and the resource's time zone. The slot buttons mark occupancy at the displayed instant. Drag a title to move an appointment or drag End to a same-day finish slot. Select the title to edit dates and times with minute precision using a keyboard or touch.
- `CraftAvailability.Book` expands up to 52 daily or weekly occurrences at the same local time. A holiday, closed day, overlap, ambiguous or nonexistent local endpoint rejects the request as a whole. Series members share a series ID. Edits and drags apply to one occurrence. The sample keeps data in memory. Recheck availability and authorization within a transaction before committing changes to shared storage.
- `CraftGantt` uses inclusive `CraftScheduleItem` dates and finish-to-start `TaskDependency(Before, After)` ID pairs. Missing tasks and cycles are rejected. Timing violations appear alongside the affected tasks. The chart leaves project dates under application control.

## Everyday controls

The [interactive sample](../../../Samples/Craft.CSS.Showcase/EverydayControlsDemo.razor) at `/everyday` demonstrates these controls. Load the standard Craft.CSS bundle and Blazor static assets. The library's JS initializer enables focus selection, search shortcuts, Caps Lock hints, OTP paste filtering and Enter on tag inputs.

```razor
<CraftSearchInput Label="Search trails" @bind-Value="_query" DebounceInterval="300" />
<CraftTextInput Label="Weight" Prefix="≈" Suffix="kg" SelectOnFocus
                Clearable CharacterCounter Immediate @bind-Value="_weight" />
<CraftTimePicker Label="Start" Interval="30" TwelveHour @bind-Value="_start" />
<CraftRangeSlider Label="Budget" Max="200" Step="5" @bind-Value="_budget" />
```

- Field options include `AutoFocus`, `SelectOnFocus`, `Required` with optional `ShowRequiredIndicator`, `Density` and `Variant` (Outlined, Standard or Filled). Use `Prefix`, `Suffix`, `StartAdornment` and `EndAdornment` on fields with a single primary control. Keep essential units in the accessible label.
- Text inputs and areas commit on change by default. `Immediate` publishes as you type. Positive `DebounceInterval` delays updates in milliseconds and flushes on change. Search defaults to 250 ms. Alt + / focuses the first shortcut-enabled search, Escape clears it and `Loading` announces activity.
- `CraftPasswordInput` includes a reveal action, Caps Lock warning and optional strength checklist. The checklist is guidance only. `CraftOtpInput` uses one text field with a moving caret, leading zeros, paste and one-time-code autofill. Use model validation for length and verify credentials and codes on the server. Avoid logging these values.
- `CraftTimePicker` binds a nullable TimeOnly and accepts Min, Max and a minute interval. Supply a value on that interval. `CraftTagInput` binds a string array. Enter or Add tag commits trimmed text and blocks case-insensitive duplicates. Use MinLength on the model to require tags.
- `CraftSlider` uses double values and optional Marks. `CraftRangeSlider` binds a `CraftRange(Lower, Upper)`. Tab reaches each thumb. Set ordered limits and step-aligned values. `CraftRating` accepts 0–5 and half stars by default. `CraftColorPicker` binds a six-digit hex string with palette, native colour chooser and RGB editors.
- Use `CraftSegmentedControl` with unique string Options, `CraftSplitButton` with OnPrimary and CraftMenuItem children, and `CraftLoadingButton` with an awaited OnClick callback. `CraftClearButton` takes an OnClick handler. `CraftCopyButton` needs browser clipboard permission and a secure context.
- `CraftInlineEdit` saves on Enter and cancels on Escape. `CraftExpandableText` shortens long strings. `CraftHoverCard` previews noninteractive content on focus or hover. `CraftBackToTop` links to a focusable TargetId. `CraftScrollArea` uses the --craft-scroll-height variable. `CraftSkeleton` displays loading lines.
- Inside EditForm put `<CraftFormFeedback WarnOnLeave />` after DataAnnotationsValidator. Use novalidate for Blazor-managed errors. The component shows a summary and focuses the first invalid control on validation. Call EditContext.MarkAsUnmodified() only after saving successfully. The guard tracks changes reported to the edit context. Browser prompts depend on user interaction.
- To offer undo, pass an EventCallback as the third argument of CraftNotificationService.Show. Dismissing, evicting or consuming the notification removes the action. The application owns the reversal and any persistent writes.
