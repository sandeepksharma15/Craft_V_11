# Craft.Data.Extensions

Optional EF Core query helpers formerly in Craft.Extensions and Craft.Expressions. Add this
reference only when using these APIs. Public namespaces remain `Microsoft.EntityFrameworkCore`
and `System.Linq.Expressions`. Craft.Data and Craft.Repositories do not depend on this package.

- Safe materialization/count helpers, conditional include and auto-include control.
- Legacy anonymous query-filter inspection/rewrite. These helpers reject named or multiple filters instead of choosing one or accidentally clearing them. Rewriting is not supported when any other entity has a query filter. For Craft soft-delete restoration, use the existing repository or Data APIs.
- Explicit `IgnoreQueryFiltersIf` is trusted server-only access, just like EF's IgnoreQueryFilters.
  Never expose it as a client option. It may bypass authorization filters; use selective EF
  named filters only in explicitly authorized operations.

Craft.Expressions no longer installs EF Core or auto-imports obsolete folder namespaces.
The ordinary expression composition APIs remain in their existing namespaces.

The original QueryableExtensions 100% line coverage requirement follows the relocated tests into solution CI.
