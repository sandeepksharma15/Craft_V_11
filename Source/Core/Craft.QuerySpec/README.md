# Craft.QuerySpec

Craft.QuerySpec describes queries without referencing EF Core or ASP.NET Core. It separates client construction, the wire contract and server execution:

- `IQueryBuilder<T>` / `QueryBuilder<T>` and `IFilterGroupBuilder<T>` / `FilterGroupBuilder<T>` provide fluent client construction. Serialize the result of `Build()`, not the builder.
- `Query<TEntity>` is an immutable **server-side** specification. Application code supplies typed predicates and ordering, and can request known navigation paths.
- `QueryRequest` is an **HTTP request** containing filter groups, sort aliases and paging options. A server-owned `QueryPolicy<TEntity>` turns allowed aliases and operators into a specification. Do not deserialize an expression or accept navigation paths from the caller.

## Query from server code

Register a query repository instead of a standard repository for the same entity:

```csharp
services.AddCraftRepositories<AppDbContext>(repositories => repositories
    .AddQuery<Customer, long>());
```

Inject `IQueryReadRepository<Customer, long>`. Supply the projection as an expression so EF can select the required columns:

```csharp
Query<Customer> query = new Query<Customer>()
    .Where(customer => customer.IsActive)
    .OrderBy(customer => customer.Name);

Page<CustomerSummary> page = await repository.PageAsync(
    query,
    customer => new CustomerSummary(customer.Id, customer.Name),
    page: 1,
    pageSize: 20,
    cancellationToken: cancellationToken);
```

Queries keep the context's global filters and read without change tracking. The repository appends the entity ID as an ordering tie-breaker. List and page sizes are bounded by repository options; EF offsets above `int.MaxValue` are rejected. Count and existence use the filtered set without ordering, includes or paging. A page reads its count and items separately, so the total is not a snapshot under concurrent writes.

Use `Include` only with server-owned paths. `WithDetails` requests includes configured by the repository, not an automatic walk of the entity graph. A projected response contains only what its projection selects; includes are not a way to control its shape.

## Expose a bounded HTTP query

Choose `QueryReadController`, `QueryEntityController` or `QuerySoftDeleteEntityController` to match the endpoint's normal CRUD capabilities. Default-key controller variants allow omitting the final key argument, and CRUD
query controllers can accept one `IQueryRepository<TEntity>` instead of separate
read/write interfaces (use the explicit-key variant when needed). Provide a
fixed DTO projection and a policy configured before serving requests:

```csharp
private static readonly QueryPolicy<Customer> _queryPolicy = new QueryPolicy<Customer>()
    .Allow("name", customer => customer.Name, true, FilterOperator.Equal, FilterOperator.Contains);

protected override QueryPolicy<Customer> QueryPolicy => _queryPolicy;

protected override Expression<Func<Customer, CustomerSummary>> Projection
    => customer => new CustomerSummary(customer.Id, customer.Name);
```

Field aliases are case-sensitive. Allow only the operations and fields that this endpoint should reveal. Authentication and EF filters remain in effect, but the allowlist does not authorize access to individual rows. Apply any additional application-level row scope before executing **all three** operations, including count and existence.

| Relative endpoint | Client method | Success payload |
| --- | --- | --- |
| `POST query` | `SearchAsync` | `Page<TResponse>` |
| `POST query/count` | `QueryCountAsync` | `long` |
| `POST query/any` | `QueryAnyAsync` | `bool` |

All three validate `QueryRequest`; count and existence do not apply its paging to the result. Invalid requests receive HTTP 400, and query-policy errors appear under `query` in validation problem details. Unknown JSON members are rejected. Clients cannot choose projection fields, disable query filters, or delete by query. The optional `IncludeDetails` flag can only request repository-configured includes.

For each controller variant, the matching client is `HttpQueryReadService`, `HttpQueryService` or `HttpQuerySoftDeleteService`. The client uses the existing `HttpResult<T>` contract:

```csharp
QueryRequest request = new QueryBuilder<CustomerSummary>()
    .Where("active", true)
    .Group(FilterLogic.Or, group => group
        .Where("city", "Delhi")
        .Where("city", "Mumbai"))
    .Search("name", "%Sharma%")
    .OrderBy("name")
    .SetPage(1, 20)
    .Build();

HttpResult<Page<CustomerSummary>> response = await client.SearchAsync(request, cancellationToken);
```

The endpoint must allow every alias and operator used above (`active`/`city` equality, `name` LIKE and sorting).

Nested groups use `FilterLogic.And` or `FilterLogic.Or`. Membership operators take JSON arrays; `IsNull` and `IsNotNull` do not need a value. The default request is page 1 with 20 items. The default policy allows up to 200 items per page, subject to the repository's own maximum for search; it also caps nesting, filter nodes, sort fields, membership values and individual filter-value size. Hosts should configure their own HTTP request-size limit.

## Builders and V10 search behavior

Builders are mutable, intended for one component/request at a time. `Build()` snapshots filter values, child groups, search groups and sort orders into independent read-only collections. `Clear()` resets the builder; it does not change previous requests. A child passed to `Group` is snapshotted when its configuration callback returns. There is no implicit global registration; inject the interface with a suitable transient lifetime if needed.

`Where(field, value, operation)` defaults to equality. Use arrays for `In`/`NotIn`, and omit the value for `IsNull`/`IsNotNull`. Typed member selectors produce the exact case-sensitive member path: `row => row.Name` sends `Name`, and `row => row.Address.City` sends `Address.City`. Use string aliases when the public API uses a different name, such as `name`. The server maps each alias to its own selector; clients do not need entity types. Computed expressions, method calls and captured members are rejected as field selectors.

Repeated `OrderBy` calls append sort priorities, as in V10; the optional `descending` flag applies to that field. Duplicate fields are rejected. `SetPage` uses **one-based** page numbers and validates the representable EF offset. Server policy and repository limits remain authoritative even when the builder accepts the request.

```csharp
QueryRequest request = new QueryBuilder<CustomerSummary>()
    .Search("name", "%Sharma%", searchGroup: 1)
    .Search("email", "%@example.org", searchGroup: 1)
    .Search("code", "VIP!_%", searchGroup: 2, escapeCharacter: "!")
    .Build();
```

This means `(name LIKE '%Sharma%' OR email LIKE '%@example.org') AND code LIKE 'VIP!_%' ESCAPE '!'`. Ordinary filters are also ANDed with these groups. The server must explicitly allow `FilterOperator.Like` for each alias. Search group numbers only identify groups; they do not grant permissions.

LIKE supports `%` (zero or more characters) and `_` (one character). Backslash is the default escape across providers. An explicit escape overrides it and treats wildcard characters literally: `!%`, `!_`, and `!!` with escape `!`. A non-null escape must be one non-surrogate character. Patterns ending in an incomplete escape are rejected before database execution. Double the escape character to match it literally; this is an intentional difference from provider-dependent V10 backslash handling. Empty patterns remain valid (matching empty strings); null patterns are invalid. Unlike V10, the builder does not silently discard empty search terms. `Contains`, `StartsWith` and `EndsWith` continue to treat their input as literal text.

`FilterOperator.NotLike` is also available through `Where` or a `QueryFilter`. For an escaped NOT LIKE, set `QueryFilter.EscapeCharacter`. Both LIKE operators exclude null fields; explicitly OR an `IsNull` filter if nulls should match. Request pattern values become EF parameters. Execution stays database-side for rows, paging, counts and existence. `QueryFunctions.Like` is a server expression marker translated by the repository; it deliberately throws if executed in memory. `Craft.QuerySpec` still has no EF dependency.

Case sensitivity, accents, Unicode details and provider-specific wildcard syntax follow the database/provider collation. No cross-provider case-insensitive behavior is implied. LIKE on string-backed value objects is not inferred from client types; expose an explicitly translatable string selector in the server policy and verify its mapping on your provider.

## V10 compatibility boundaries

| V10 capability | V11 behavior and reason |
| --- | --- |
| Fluent filters, sorting, paging and search | Builders generate the existing bounded JSON contract; operators and search grouping execute through the existing HTTP endpoints. |
| Expression predicates | `Query<T>.Where(predicate)` remains available in trusted server code. Frontends use member/value filters and nested groups; arbitrary executable expressions are not an HTTP contract. |
| Mutable query and custom converters | Builders are mutable; requests are snapshots and use standard System.Text.Json. V10 serialized JSON is not wire-compatible; migrate calls to `Build()`. |
| Client-selected DTO projections / SelectMany | Responses retain server-defined DTO projections. Dynamic selection needs a separate allowlisted response contract, field authorization and collection/paging semantics; it is not silently enabled by this change. |
| Includes / automatic graph discovery | Server `Query<T>.Include` and repository-defined `WithDetails` remain. Arbitrary client paths and graph discovery could expose data or create unbounded joins. |
| Tracking / split queries / ignoring filters | Database execution settings stay server-owned. Tenant and soft-delete filters cannot be disabled by a request. |
| Post-processing delegates | Remain application code; delegates cannot be represented safely by the transport contract. |
| Get-one/get-all/delete-by-query HTTP routes | Existing paged search/count/any routes remain. Server repositories already support first/single/bounded lists; deletion requires a separately defined authorization, concurrency and audit contract. |

These are explicit boundaries of this implementation, not a claim of full V10 API parity. Builders, wire models, policies, expressions and specifications are organized in responsibility folders under the existing `Craft.QuerySpec` namespace.

## Further reading

- [Craft.Repositories](../../Data/Craft.Repositories/README.md)
- [Craft.Controllers](../../Web/Craft.Controllers/README.md)
- [Craft.HttpServices](../../Web/Craft.HttpServices/README.md)

## Verification

From the repository root:

```sh
dotnet test --project Tests/Core/Craft.QuerySpec.Tests/Craft.QuerySpec.Tests.csproj --configuration Release
```

[Solution CI](../../../.github/workflows/solution.yml) also checks 100% line and branch coverage for the query library and integrations on Linux and Windows. EF translation depends on the provider; verify application selectors, projections and string matching on the database you deploy.
