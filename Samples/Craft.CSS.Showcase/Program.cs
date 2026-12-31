using CraftModules;
using Craft.Blazor.Application;
using Craft.CSS.Showcase;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<Craft.Blazor.CSS.CraftNotificationService>();
builder.Services.AddScoped<StarterUI.RequestBoard>();
builder.Services.AddWorkspace<CraftWorkspace.DemoWorkspace>(app => app.AddModule<CraftWorkspace.WorkModule>());
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
WebApplication app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
