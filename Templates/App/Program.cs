using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using StarterUI;
using StarterUI.Hosting;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddApplicationServices();

WebApplication app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStatusCodePagesWithReExecute("/missing", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
