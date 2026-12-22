using System.Linq.Expressions;
using Craft.Catalog.Models;
using Craft.Controllers;
using Craft.QuerySpec;
using Craft.Repositories;
using Craft.MultiTenant;
using MapsterMapper;
using Microsoft.Extensions.Options;

namespace Craft.Catalog.Controllers;

[RequireTenant]
public sealed class ProductsController(IQueryReadRepository<Product, int> queries, IRepository<Product, int> repository,
    IOptions<RepositoryOptions> options, IMapper mapper)
    : QuerySoftDeleteEntityController<Product, ProductDto, ProductInput, ProductInput, int>(queries, repository, options, mapper)
{
    private static readonly QueryPolicy<Product> _policy = new QueryPolicy<Product>()
        .Allow(nameof(ProductDto.Name), product => product.Name, true, FilterOperator.Equal, FilterOperator.Contains, FilterOperator.Like)
        .Allow(nameof(ProductDto.Category), product => product.Category, true, FilterOperator.Equal, FilterOperator.In, FilterOperator.Like)
        .Allow(nameof(ProductDto.PriceInCents), product => product.PriceInCents, true, FilterOperator.GreaterThanOrEqual, FilterOperator.LessThanOrEqual);

    protected override QueryPolicy<Product> QueryPolicy => _policy;

    protected override Expression<Func<Product, ProductDto>> Projection
        => product => new ProductDto(product.Id, product.Name, product.Category, product.PriceInCents, null);

    protected override void ApplyUpdate(ProductInput model, Product entity)
        => Mapper.Map(model, entity);
}
