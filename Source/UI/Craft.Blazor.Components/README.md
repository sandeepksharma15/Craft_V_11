# Craft.Blazor.Components

Optional render-mode independent interactive controls. Add a project/package
reference and `@using Craft.Blazor.Components`; no service registration, CSS
library or JavaScript is needed. Native HTML, Razor and Craft.Blazor.Primitives
remain independent.

```razor
<Stack Gap="12">
    <Row Gap="8" Wrap="true">
        <button type="button" @onclick="RefreshAsync">Refresh</button>
        <Spacer />
        <span>@Summary</span>
    </Row>
    <ContentState State="@State" Retry="RefreshAsync">
        <p>@Content</p>
    </ContentState>
    <Pager Pagination="@Page.Pagination" PageChanged="LoadPageAsync" />
</Stack>
```

Layout Gap is pixels; Align and Justify are CSS values. Grid Columns and
Column Span are positive integers. Style/class and other attributes are
native; a caller's style is appended after the default layout style.

ContentState explicitly distinguishes loading, ready, empty and failure
states, with optional templates. Pager consumes Craft.Core PageInfo and
reports page requests; it never fetches data or invents total counts. Keep
native controls when a layout wrapper is unnecessary.
