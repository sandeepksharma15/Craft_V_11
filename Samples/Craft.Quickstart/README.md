# Craft Quickstart: a small personal library

Start here before the comprehensive [Catalog sample](../Craft.Catalog/README.md).
This is a deliberately small consuming application, created without Catalog or V10
implementation dependencies. It demonstrates a real SQLite database, query-enabled
CRUD with soft deletion and concurrency, a typed HTTP client, native role authorization
and a static Blazor library page written with semantic primitives.

## Run

From the repository root, using the .NET 11 SDK (11.0.101 or later supported patch):

```sh
dotnet run --project Samples/Craft.Quickstart
dotnet test --project Tests/Samples/Craft.Quickstart.Tests --configuration Release
```

The executable runs a create/search/update/delete/restore workflow, then exits.
Integration tests also request the rendered library page and verify native role
authorization. The application runs only in **TestServer**, uses a private in-memory
SQLite database, and has no network listener, passwords, or configuration secrets.
The sample's role header is a test mechanism, never production authentication.

For an app outside this solution, use the same source with versioned package
references. See the [local package feed and external verification](../../docs/NuGet-Packaging.md).

## The consuming application

Three direct Craft project references are sufficient:

- Craft.Controllers (includes repositories, persistence, QuerySpec and Core)
- Craft.HttpServices (typed HTTP client)
- Craft.Blazor.Primitives (optional semantic elements and flow)

The sample additionally references the EF Core SQLite provider and TestHost.
Identity, permissions, tenancy, audit, cache, outbox, notifications, logging
providers and MudBlazor are not imported. The solution CI checks this dependency
boundary. Use direct references to Craft.Data and your provider instead when
only persistence is needed; no web package is required by the persistence layer.

### 1. Define a model and context

```csharp
public sealed class Book : BaseEntity
{
    [MaxLength(120)]
    public string Title { get; set; } = string.Empty;

    public bool IsRead { get; set; }
}

public sealed class LibraryContext(DbContextOptions<LibraryContext> options) : CraftDbContext(options)
{
    public DbSet<Book> Books => Set<Book>();
}
```

The default key is a compiled long in this checkout. Use explicit generic key
variants if your application needs another key type. The sample does not refer
to the repository's generated KeyType alias.

### 2. Configure persistence, repository and controller mapping

The three Craft calls in [LibraryRegistration.cs](Hosting/LibraryRegistration.cs)
are the complete application-level framework setup:

```csharp
services.AddCraftDbContext<LibraryContext>(options => options.UseSqlite(connection),
    features => features.UseSoftDelete().UseConcurrency());

services.AddCraftRepositories<LibraryContext>(repositories => repositories.AddQuery<Book>());

services.AddCraftControllers(mapping =>
{
    mapping.NewConfig<BookInput, Book>()
        .IgnoreNonMapped(true)
        .Map(book => book.Title, input => input.Title)
        .Map(book => book.IsRead, input => input.IsRead);
    mapping.NewConfig<Book, BookDto>()
        .Map(dto => dto.ETag, book => ConcurrencyTags.Get(book));
});
```

Use ordinary host authentication, authorization, exception handling and endpoint
mapping. These are intentionally not hidden inside the registration. Mapping is
host-local; explicitly allow editable properties. The sample's separate request
DTO and fixed query projection prevent client selection of persistence or sensitive fields.

The sample uses an explicit local connection solely for TestServer; a normal
application configures its provider and connection string through its host.
A normal startup project also discovers controllers without the sample's
explicit AddApplicationPart, which is used to support invocation from the test assembly.

### 3. Select the required controller capabilities

[BooksController.cs](Controllers/BooksController.cs) derives from
`QuerySoftDeleteEntityController<Book, BookDto, BookInput, BookInput>` with three
constructor dependencies: `IQueryRepository<Book>`, `IOptions<RepositoryOptions>`,
and `IMapper`. The controller sets a native Librarian role requirement, explicit
update mapping, a fixed projection and a small query allowlist. It does not
implement or override the inherited CRUD HTTP routes.

Inject the read-only `IQueryReadRepository<Book>` or `IReadRepository<Book>`
when writes are not required. A basic CRUD controller can use the simpler
`EntityController` and an ordinary repository.

### 4. Use the typed client

The executable uses an existing generic implementation directly; no application
service class or interface is necessary for unmodified CRUD.

```csharp
IHttpQuerySoftDeleteService<BookDto, BookInput, BookInput> books =
    new HttpQuerySoftDeleteService<BookDto, BookInput, BookInput>(http, "api/books", mapper);

QueryRequest query = new QueryBuilder<BookDto>()
    .Where(book => book.IsRead, false)
    .OrderBy(book => book.Title)
    .Build();

HttpResult<Page<BookDto>> result = await books.SearchAsync(query);
```

Keep the original ETag when editing/deleting. Use the deletion response or
a deleted-item read to obtain the original token when restoring. The sample
tests stale-token rejection and restored data. The host controls the client
credentials and the mapper; no implicit token acquisition or global mapping
is added.

### 5. Render an ordinary role-only Blazor page

[LibraryPage.razor](Components/LibraryPage.razor) is a static SSR page with a native
`[Authorize(Roles = "Librarian")]` attribute, `IReadRepository<Book>` and semantic
elements:

```razor
<Section aria-label="Library">
    <H1>My Library</H1>
    <Ul>
        <ForEach Items="@_books" Context="book">
            <ItemTemplate>
                <Li @key="book.Id">@book.Title</Li>
            </ItemTemplate>
        </ForEach>
    </Ul>
</Section>
```

There is no registration, CSS, JS or permission package required for these
elements. This page uses scoped request services because it is statically
rendered. Interactive components must use the host-neutral API transport
shown in Catalog rather than sharing an EF request context across a circuit.

## Choose only what you need

| Consumer | Setup |
| --- | --- |
| Relational data only | Reference Craft.Data + EF provider; implement IEntity or IEntity<TKey> for a plain entity, inherit CraftDbContext, call AddCraftDbContext(options => ...). |
| Soft deletion and optimistic concurrency | Derive BaseEntity and explicitly select UseSoftDelete and UseConcurrency. BaseEntity already declares both entity contracts; it is not a feature-free entity. |
| Repositories and queries | AddCraftRepositories with Add or AddQuery per entity. Use IReadRepository/IQueryReadRepository for reads, IRepository/IQueryRepository for writes. |
| Native role-only app | Authenticate and authorize using ASP.NET Core; granular permissions and their EF storage are unnecessary. |
| Granular permissions, tenants and other optional features | Add the packages and explicit feature registration/policies you actually need. See Catalog and individual project READMEs for real integration examples. |

For persistent applications, use normal EF design-time tooling and migrations
with the same configured features as the running host. The temporary demo uses
EnsureCreated for each empty, disposable test database, not migrations; never
use this as a migration strategy for production data. The Catalog exercises
real migrations, and the Data README documents the design-time workflow.

Read the [consumer simplicity audit](../../docs/Consumer-Simplicity-Audit.md) for
measured setup changes and deliberately retained safeguards.
