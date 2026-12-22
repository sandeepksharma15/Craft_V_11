using Craft.Catalog.Models;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Services;
using MapsterMapper;

namespace Craft.Catalog.Client;

public interface IProductsService : IHttpQuerySoftDeleteService<ProductDto, ProductInput, ProductInput, int>;

public sealed class ProductsService(HttpClient client, IMapper mapper)
    : HttpQuerySoftDeleteService<ProductDto, ProductInput, ProductInput, int>(client, "api/products", mapper), IProductsService;
