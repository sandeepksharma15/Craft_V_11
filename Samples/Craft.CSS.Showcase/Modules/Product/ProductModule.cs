namespace CraftModules.Product;

public sealed class ProductModule() : StarterModule("product", "Product")
{
    public override void Register(Craft.Blazor.Application.ApplicationBuilder builder)
        => builder.AddPage<ProductPage>("product", "Records", Title, "Name Category", Read);

    public override void Configure(IServiceCollection services) => services.AddScoped<ProductService>();
}
