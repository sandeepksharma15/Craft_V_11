using StarterUI;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddHealthChecks();

WebApplication app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(handler => handler.Run(context => context.Response.WriteAsync("Unable to load this page.")));
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAntiforgery();
app.MapHealthChecks("/health/live");
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
