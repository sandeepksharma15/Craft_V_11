# Craft.Blazor.CSS.Http

Use the optional CraftQueryGrid when a V11 IHttpQueryService already owns server requests. Reference this package and use the same Craft.CSS stylesheet as the [generic grid](../Craft.Blazor.CSS/README.md).

```razor
@using Craft.Blazor.CSS
@using Craft.Blazor.CSS.Http
@using Craft.HttpServices.Abstractions
@using Craft.QuerySpec
@inject IHttpQueryService<UserDto> Users

<CraftQueryGrid TEntity="UserDto" HttpService="Users" QueryBuilder="Configure"
                ItemKey="user => user.Id" Title="Users">
    <CraftGridColumn PropertyExpression="user => user.Name" Searchable Sortable />
    <CraftGridColumn PropertyExpression="user => user.Email" Searchable />
</CraftQueryGrid>

@code {
    private static void Configure(IQueryBuilder<UserDto> query) => query.Where("Active", true);
}
```

Register the service in the host. QueryBuilder adds external filters and details to a fresh builder per request. Let the grid own page and sort fields. Call RefreshAsync when captured filter values change, or use a new component key to start again. Search builds an OR group of Contains filters. Column filters are ANDed with the screen's existing conditions. Use string fields for Contains and configure the server's allowed field aliases, operators and paging limits. Server policies must enforce access independently of the UI. An unsuccessful HTTP outcome produces the grid's retry state.

With AllowAdvancedFilters enabled, the adapter translates GridRequest.Conditions to a nested AND or OR group. It passes typed values to the V11 query builder. Authorize the corresponding field names and comparison operators in the query policy. When exporting multiple pages, apply a deterministic tie breaker on the server.
