# Craft.CSS and Craft.Blazor.CSS

Craft.CSS provides native styles for HTML. Craft.Blazor.CSS supplies reusable Razor components and interactive behavior. The design follows PatternFly's separation of layouts, components and application patterns. The sample uses its own visual language and depends on no PatternFly assets.

## Implementation guide

| Milestone | Responsibility | Where to start |
| --- | --- | --- |
| 1 | Shared rendering, attributes, element references, mouse and keyboard callbacks | CraftComponentBase |
| 2 | Typography, layout, graphics, actions and feedback | CraftScope, CraftStack, CraftCard, CraftButton |
| 3 | Typed controls, field labels, descriptions and validation messages | Forms/CraftInputBase.cs |
| 4 | Focus, keyboard navigation and overlay dismissal | Navigation and wwwroot/navigation.js |
| 5 | Adaptive data grid, queries and exports | [Grid guide](Craft-Grid.md) |
| 6 | Shell, dashboard, page states, master-detail and CRUD | Patterns and [Trail operations](../Samples/Craft.CSS.Showcase/TrailOperations.razor) |
| 7 | Trees, hierarchical tables, range filters, date ranges, notifications and confirmations | [Team planning](../Samples/Craft.CSS.Showcase/AdvancedDemo.razor) and [usage guide](../Source/UI/Craft.Blazor.CSS/README.md#advanced-enterprise-controls) |
| 8 | Inline editing, batch actions, column layout, grouping, summaries and virtual scrolling | [Equipment management](../Samples/Craft.CSS.Showcase/ManagementDemo.razor) and [grid options](../Source/UI/Craft.Blazor.CSS/README.md#grid-management) |
| 9 | Searchable selections, masks, date-time input, rich text, streaming uploads, commands and shortcuts | [Trip briefing](../Samples/Craft.CSS.Showcase/ProductivityDemo.razor) and [usage guide](../Source/UI/Craft.Blazor.CSS/README.md#input-and-productivity-components) |
| 10 | SVG charts, dashboard widgets, KPIs and calculator-style decimal masks | [Trail performance](../Samples/Craft.CSS.Showcase/DashboardDemo.razor) and [dashboard guide](../Source/UI/Craft.Blazor.CSS/README.md#dashboard-and-visualization) |
| 11 | Calendar, scheduling, timelines, drag and drop, Kanban and split panels | [Trail planning](../Samples/Craft.CSS.Showcase/PlanningDemo.razor) and [planning guide](../Source/UI/Craft.Blazor.CSS/README.md#planning-components) |
| 12 | Resource scheduling, recurring appointments, drag and resize, Gantt dependencies | [Crew scheduling](../Samples/Craft.CSS.Showcase/SchedulerDemo.razor) and [scheduling guide](../Source/UI/Craft.Blazor.CSS/README.md#resource-scheduling) |
| 13 | Everyday inputs, interaction controls, validation, undo and loading feedback | [Everyday controls](../Samples/Craft.CSS.Showcase/EverydayControlsDemo.razor) and [usage guide](../Source/UI/Craft.Blazor.CSS/README.md#everyday-controls) |
| 14 | Dashboard, portal and focused intake layouts, Visual Studio and CLI templates | [Live gallery](../Samples/Craft.CSS.Showcase/StarterGallery.razor) and [starter kit](../Templates/README.md) |
| 15 | Application startup, validated configuration, hosting checks and SDK-first layouts | [Foundation](Application-Foundation.md) and [layout guide](../Samples/Craft.CSS.Showcase/LayoutGuide.razor) |

Use the shared base and Craft.Utilities builders for root attributes, classes and styles. Prefer native elements with keyboard behavior. Keep JavaScript scoped to the owning component and dispose its listeners. Use the default Blazor EditContext with an appropriate validator for standalone forms. Required markup communicates intent to the browser. Annotate the model to enforce the same rule during validation.

## Layout and themes

The [stylesheet](../Source/UI/Craft.CSS/README.md) layers tokens, foundations, layouts, components, patterns, utilities and configuration. Set semantic properties such as `--craft-color-primary` in the application configuration. Components consume them through CSS variables. Override a specific component property to limit a change to that component. Use the theme, density and high contrast parameters of CraftScope and the native dir attribute.

Container widths govern layout. Cards adapt at 24rem, the grid presents cards below 48rem, master-detail moves side by side at 60rem and the shell places navigation alongside the page at 68rem. Each measures its own available inline size.

## Run the showcase

```sh
dotnet run --project Samples/Craft.CSS.Showcase --urls http://127.0.0.1:5270
```

Open /layouts to build from an empty SDK project, /starters to try the three project layouts, /everyday for input controls and form feedback, /scheduler for timed bookings and project dependencies, /planning for the crew calendar and Kanban board, /enterprise for an in-memory schedule, /dashboard for charts and numeric masks, /advanced for team planning, /management for stock and movement logs, /grid for data operations, /forms for validation, /productivity for trip briefings, /navigation for keyboard interactions, /blazor for basic components and /studio.html for live appearance controls. The schedule resets on reload. Production applications must enforce permissions, validate writes on the server and handle storage and concurrency.

With Python Playwright and Chromium installed, run the following against the host. Set CHROMIUM_PATH to use an installed Chromium. Omit the axe argument to run interaction checks alone.

```sh
python3 .github/scripts/verify-craft-enterprise.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-grid.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-management.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-productivity.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-dashboard.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-planning.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-scheduler.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-everyday.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-starters.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
python3 .github/scripts/verify-craft-layouts.py http://127.0.0.1:5270 --axe /path/to/axe.min.js
```

Follow up with Firefox and WebKit checks, manual screen reader testing and reviewed visual baselines before treating browser coverage as complete.
