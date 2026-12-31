using CraftModules;
using Craft.Blazor.Application;
using System.Threading.RateLimiting;
using Craft.Blazor.CSS;
using Craft.Data;
using Craft.Emails;
using CraftDesk.Administration;
using CraftDesk.Components.Account;
using CraftDesk.Components;
using CraftDesk.Data;
using CraftDesk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
IServiceCollection services = builder.Services;
var access = new AccessPolicy(builder.Configuration["Tenant"]);
services.AddSingleton(access);
services.AddScoped<AccessDirectory>();
services.AddWorkspace<WorkspaceStore>(app => app.AddModule<CraftWorkspace.WorkModule>()
    .AddLink("administration", "Management", "Administration", "administration", "accounts permissions history", AccessPolicy.ReadAudit));
services.AddSingleton<IAuthorizationHandler, CapabilityHandler>();
services.AddAuthorization(options =>
{
    foreach (var permission in access.Catalog.Definitions)
        options.AddPolicy(permission.Code, policy => policy.RequireAuthenticatedUser()
            .AddRequirements(new Capability(permission.Code)));
});
if (builder.Configuration["Tenant"] is not null)
    services.PostConfigure<DataProtectionOptions>(options => options.ApplicationDiscriminator += "/" + access.Scope);

@@HOSTING@@
services.AddHttpsRedirection(options => options.HttpsPort = builder.Configuration.GetValue("HttpsPort", 443));
services.AddRazorComponents().AddInteractiveServerComponents();
services.AddScoped<CraftNotificationService>();
services.AddCascadingAuthenticationState();
services.AddScoped<IdentityRedirectManager>();
services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();
services.AddAuthentication(options =>
{
    options.DefaultScheme = IdentityConstants.ApplicationScheme;
    options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
}).AddIdentityCookies();

services.ConfigureApplicationCookie(options =>
{
    var login = options.Events.OnRedirectToLogin;
    var denied = options.Events.OnRedirectToAccessDenied;
    options.Events.OnRedirectToLogin = context =>
    {
        if (!context.Request.Path.StartsWithSegments("/api/modules"))
            return login(context);

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (!context.Request.Path.StartsWithSegments("/api/modules"))
            return denied(context);

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };

    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
});
services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(1));
string? connection = builder.Configuration.GetConnectionString("Accounts");
if (string.IsNullOrWhiteSpace(connection))
{
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("Configure ConnectionStrings:Accounts.");

    string path = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "accounts.db");
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    connection = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
}
services.AddCraftDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
services.AddIdentityCore<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = true;
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 12;
    options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
}).AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

if (builder.Environment.IsDevelopment())
    services.AddScoped<IEmailSender<ApplicationUser>, PickupEmailSender>();
else
{
    services.AddCraftSmtpEmails();
    services.AddOptions<SmtpEmailOptions>().BindConfiguration("Email");
    services.AddScoped<IEmailSender<ApplicationUser>, SmtpAccountSender>();
}

services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments("/Account")
            ? RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter("other"));
});

WebApplication app = builder.Build();
bool migrate = args.Contains("--migrate");
if (app.Environment.IsDevelopment() || migrate)
{
    await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
    if (migrate)
        return;
}

if (args.Contains("--provision"))
{
    if (args is not ["--provision", string accountId, string role])
        throw new InvalidOperationException("Use --provision <confirmed-account-id> <role>.");

    await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
    AccessDirectory directory = scope.ServiceProvider.GetRequiredService<AccessDirectory>();
    await directory.ProvisionAsync(accountId, role, app.Lifetime.ApplicationStopping);
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/administration"))
        context.Response.Headers.CacheControl = "no-store";

    context.Response.Headers["Referrer-Policy"] = "strict-origin";
    await next();
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapHealthChecks("/health/live");
app.MapStaticAssets();
app.MapModules();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.MapAdditionalIdentityEndpoints();
app.Run();
