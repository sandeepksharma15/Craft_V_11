# Craft.Blazor.Search

Reference Craft.CSS styles and use SearchBox in an interactive Blazor host.

```razor
@using Craft.Blazor.Search
@using Craft.Search
<SearchBox SessionKey="@sessionKey" Search="FindAsync" Selected="OpenAsync" />
```

Supply a stable key per user and tenant. Change it on sign-out, scope or identity changes.
FindAsync receives a SearchQuery and CancellationToken and returns Task&lt;IReadOnlyList&lt;SearchHit&gt;&gt;.
Honor cancellation and derive SearchAccess on the server each time. OpenAsync receives a SearchHit.
Reauthorize the selected key and load fresh data. Map known kinds to trusted destinations.
Use SearchResults separately for custom search experiences.

Suggestions are debounced for 250 ms. Enter submits a content search. The last five queries are held in
component memory and clear on session change or Clear history. See WorkspaceSearch.razor in the showcase.

For advanced search bind SearchPage.Terms to HighlightTerms. Matched title words are rendered with mark
and all content uses escaped Razor output. SearchTermAsync replays a saved term through the same callback.
InputChanged lets the host reset facets on new input. See WorkspaceSearch.razor for a complete example.
