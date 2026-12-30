using Domain;
using Infrastructure;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddSingleton<IServiceCatalog, ServiceCatalog>();
builder.Services.AddProblemDetails();

WebApplication app = builder.Build();
app.UseExceptionHandler();
app.MapHealthChecks("/health/live");
// Public reference data only. Require API authorization before introducing private data.
app.MapGet("/api/services", (IServiceCatalog catalog) => catalog.List());
app.Run();
