using System.Linq.Expressions;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.Catalog.Security;
using Craft.Permissions;
using Microsoft.AspNetCore.Mvc;
using Craft.Controllers;
using Craft.MultiTenant;
using Craft.Outbox;
using Craft.QuerySpec;
using Craft.Repositories;
using MapsterMapper;
using Microsoft.Extensions.Options;

namespace Craft.Catalog.Controllers;

[RequireTenant]
[RequirePermission(CatalogProductPermissions.Read)]
public sealed class ProductsController(IQueryReadRepository<Product, int> queries, IRepository<Product, int> repository,
    IOptions<RepositoryOptions> options, IMapper mapper, CatalogDbContext context)
    : QuerySoftDeleteEntityController<Product, ProductDto, ProductInput, ProductInput, int>(queries, repository, options, mapper)
{
    private static readonly QueryPolicy<Product> _policy = new QueryPolicy<Product>()
        .Allow(nameof(ProductDto.Name), product => product.Name, true, FilterOperator.Equal, FilterOperator.Contains, FilterOperator.Like)
        .Allow(nameof(ProductDto.Category), product => product.Category, true, FilterOperator.Equal, FilterOperator.In, FilterOperator.Like)
        .Allow(nameof(ProductDto.PriceInCents), product => product.PriceInCents, true, FilterOperator.GreaterThanOrEqual, FilterOperator.LessThanOrEqual);

    protected override QueryPolicy<Product> QueryPolicy => _policy;

    protected override Expression<Func<Product, ProductDto>> Projection
        => product => new ProductDto(product.Id, product.Name, product.Category, product.PriceInCents, null);


    [RequirePermission(CatalogProductPermissions.Create)]
    public override Task<ActionResult<ProductDto>> CreateAsync([FromBody] ProductInput model, CancellationToken cancellationToken = default)
        => base.CreateAsync(model, cancellationToken);

    [RequirePermission(CatalogProductPermissions.Create)]
    public override Task<ActionResult<IReadOnlyList<ProductDto>>> CreateBatchAsync([FromBody] IReadOnlyList<ProductInput> models, CancellationToken cancellationToken = default)
        => base.CreateBatchAsync(models, cancellationToken);

    [RequirePermission(CatalogProductPermissions.Update)]
    public override Task<ActionResult<ProductDto>> UpdateAsync([FromRoute] int id, [FromBody] ProductInput model, CancellationToken cancellationToken = default)
        => base.UpdateAsync(id, model, cancellationToken);

    [RequirePermission(CatalogProductPermissions.Update)]
    public override Task<ActionResult<IReadOnlyList<ProductDto>>> UpdateBatchAsync([FromBody] IReadOnlyList<EntityUpdate<int, ProductInput>> models, CancellationToken cancellationToken = default)
        => base.UpdateBatchAsync(models, cancellationToken);

    [RequirePermission(CatalogProductPermissions.Delete)]
    public override Task<IActionResult> DeleteAsync([FromRoute] int id, CancellationToken cancellationToken = default)
        => base.DeleteAsync(id, cancellationToken);

    [RequirePermission(CatalogProductPermissions.Delete)]
    public override Task<IActionResult> DeleteBatchAsync([FromBody] IReadOnlyList<EntityReference<int>> references, CancellationToken cancellationToken = default)
        => base.DeleteBatchAsync(references, cancellationToken);

    [RequirePermission(CatalogProductPermissions.Update)]
    public override Task<ActionResult<ProductDto>> RestoreAsync([FromRoute] int id, CancellationToken cancellationToken = default)
        => base.RestoreAsync(id, cancellationToken);

    [RequirePermission(CatalogProductPermissions.Update)]
    public override Task<ActionResult<IReadOnlyList<ProductDto>>> RestoreBatchAsync([FromBody] IReadOnlyList<EntityReference<int>> references, CancellationToken cancellationToken = default)
        => base.RestoreBatchAsync(references, cancellationToken);

    protected override void ApplyUpdate(ProductInput model, Product entity)
    {
        int previousPrice = entity.PriceInCents;
        Mapper.Map(model, entity);

        if (previousPrice != entity.PriceInCents)
            context.EnqueueOutbox(new ProductPriceChanged(entity.Id, previousPrice, entity.PriceInCents));
    }
}
