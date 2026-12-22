# Reference catalog (P0 / P1.1 / P1.2)

A small product catalog with a category field and prices in integer cents. Run from the repository
root with the .NET 11 SDK:

```sh
dotnet run --project Samples/Craft.Catalog --configuration Release
dotnet test --project Tests/Samples/Craft.Catalog.Tests/Craft.Catalog.Tests.csproj --configuration Release
```

The executable creates an **in-process ASP.NET Core TestServer** and a fresh relational SQLite
database, applies the checked-in initial EF migration, and uses Craft's typed HTTP service
to create products, search by category/name, sort, page, delete and restore a row. It requires no
secrets, server installation or listening port. All data is ephemeral; the default demo client uses tenant 1. The tests also use a separate tenant/user.
The test-only authentication handler is deliberately not usable as a production credential flow;
do not copy it into a listening host. Production HTTP authentication, durable tenant membership and Blazor remain later milestones.

## Consumer setup

- [Product](Models/Product.cs) opts in to audit, soft deletion and concurrency with existing contracts.
- [CatalogDbContext](Data/CatalogDbContext.cs) inherits CraftDbContext and defines DbSets and two
  field lengths. [CatalogSession](CatalogSession.cs) configures provider and features through the
  normal fluent APIs, registers one query-enabled repository and the normal controller services.
- [ProductsController](Controllers/ProductsController.cs) declares allowed DTO fields/operators,
  a projection, and an explicit tracked-update mapping. Queries return a fixed DTO shape.
- [ProductsService](Client/ProductsService.cs) is a small interface and one-line derived implementation.
  In a listening application register the typed interface/implementation with standard
  AddHttpClient and appropriate host authentication; the sample supplies a TestServer client.
- [Program](Program.cs) builds transport-neutral QueryRequest snapshots and calls the HTTP API.
  Search projections omit ETags (server expression stays translatable); GET the individual resource
  before edit and retain its original response ETag. Do not retry ambiguous writes automatically.

The migration uses the same feature composition through a design-time factory. To add a model
change, install the EF tools matching .NET/EF 11, then run:
```sh
dotnet ef migrations add YourChange --project Samples/Craft.Catalog --output-dir Data/Migrations
```

The xUnit v3 suite verifies migration application, ordinary typed CRUD, grouped and escaped
query construction, serialization, page/count/any
consistency, denied field aliases, soft delete/restore, stale ETags, unauthenticated requests,
structured validation, safe unexpected failures and atomic audit rollback. Run the existing
provider-specific suites for SQL Server and PostgreSQL; this sample's local provider is SQLite.

## Shared ASP.NET Core integration (P1.1)

The [quote endpoint](Controllers/QuoteEndpoints.cs) is an authenticated versioned minimal API
using the same read repository as MVC and the shared Result-to-ProblemDetails adapter. Its quantity
validation returns 400 with field errors and a stable application error code; a missing product
returns 404. Native OpenAPI is enabled only in this in-process host, and its document requires
demo authentication. The tests check the actual DTO schemas, both endpoint styles, and unauthorized
requests. See [Craft.AspNetCore](../../Source/Web/Craft.AspNetCore/README.md) for explicit host policies.

## Multi-tenancy (P1.2)

The sample keeps one relational database and adds tenant ownership to Product. The second checked-in
migration backfills any original single-tenant demo products and audit identities to tenant 1; do
not copy this ownership backfill to an existing production system without an explicit migration plan.
The in-process demo uses Catalog-Demo 1/2 to simulate authenticated actors and Catalog-Tenant
main/other to select a candidate. The independent CatalogTenantAccess policy authorizes only each
actor's own tenant; disabled and unauthorized candidates fail 403. These headers are **test-only**,
never production credentials. Controllers and quote endpoint require an established scoped tenant;
the OpenAPI document remains authenticated but does not require tenancy. CatalogAuditContext uses
ICurrentTenant<long> for invariant audit attribution. Audit inspection is privileged test/setup
code, not an exposed tenant-wide endpoint. See [Craft.MultiTenant](../../Source/Security/Craft.MultiTenant/README.md)
for shared/database-per-tenant registrations, jobs, and limitations.
