namespace CraftModules.Inventory;

public sealed class InventoryModule() : StarterModule("inventory", "Inventory")
{
    public override void Register(Craft.Blazor.Application.ApplicationBuilder builder)
        => builder.AddPage<InventoryPage>("inventory", "Records", Title, "Category Supplier Warehouse Product StockTransaction", Read);

    public override void Configure(IServiceCollection services) => services.AddScoped<InventoryService>();
}
