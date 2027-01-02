using Craft.FieldDesk.Components;
using Microsoft.AspNetCore.Mvc;
using Craft.FieldDesk.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
string folder = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(folder);
string database = builder.Configuration.GetConnectionString("FieldDesk")
    ?? new SqliteConnectionStringBuilder { DataSource = Path.Combine(folder, "desk.db") }.ToString();

builder.Services.AddDbContextFactory<DeskDb>(options => options.UseSqlite(database));
builder.Services.AddIdentityCore<Member>(options =>
{
    options.Password.RequiredLength = 12;
    options.Lockout.MaxFailedAccessAttempts = 5;
}).AddEntityFrameworkStores<DeskDb>().AddSignInManager();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "FieldDesk.Session";
    options.LoginPath = "/login";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
});
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
builder.Services.AddAuthorization();
builder.Services.AddRazorComponents();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<WorkOrders>();
builder.Services.AddProblemDetails();

WebApplication app = builder.Build();
if (args is ["--migrate" or "--purge-receipts" or "--seed" or "--create-user", ..])
{
    await Setup.RunAsync(app.Services, args, app.Environment.IsDevelopment());
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-cache, no-store";
    await next();
});
app.MapStaticAssets();
app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", async (DeskDb db, CancellationToken token) =>
{
    if (!await db.Database.CanConnectAsync(token) || (await db.Database.GetPendingMigrationsAsync(token)).Any())
        return Results.StatusCode(503);

    await db.Tickets.AnyAsync(token);
    await db.Users.AnyAsync(token);
    await db.Events.AnyAsync(token);
    return Results.Ok();
});
app.MapPost("/session", async ([FromForm] string username, [FromForm] string password, SignInManager<Member> signIn) =>
{
    var result = await signIn.PasswordSignInAsync(username.Trim(), password, isPersistent: false, lockoutOnFailure: true);
    return Results.LocalRedirect(result.Succeeded ? "/" : "/login?failed=true");
});
app.MapPost("/logout", async ([FromForm] string action, SignInManager<Member> signIn) =>
{
    await signIn.SignOutAsync();
    return Results.LocalRedirect("/login");
}).RequireAuthorization();
app.MapGet("/orders.xlsx", async (HttpContext context, UserManager<Member> users, WorkOrders orders,
    string? state, string? q, CancellationToken token) =>
{
    Member? member = await users.GetUserAsync(context.User);
    if (member is null)
        return Results.Unauthorized();

    var file = await orders.ExportAsync(member, state, q, token);
    return file is null ? Results.BadRequest("Filter the queue to 500 orders or fewer.")
        : Results.File(file.Content, file.ContentType, "fielddesk.xlsx");
}).RequireAuthorization();
app.MapRazorComponents<App>();
app.Run();

public partial class Program;
