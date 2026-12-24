using Craft.Quickstart.Data;
using Craft.Quickstart.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Craft.Quickstart.Hosting;

/// <summary>Disposable in-process demonstration. There is no listening network socket.</summary>
public sealed class QuickstartHost : IAsyncDisposable
{
    #region Fields

    private readonly WebApplication _app;
    private readonly SqliteConnection _connection;

    #endregion

    #region Constructors

    private QuickstartHost(WebApplication app, SqliteConnection connection)
    {
        _app = app;
        _connection = connection;
    }

    #endregion

    #region Methods

    public static async Task<QuickstartHost> StartAsync(CancellationToken cancellationToken = default)
    {
        SqliteConnection connection = new("Data Source=:memory:");
        WebApplication? app = null;

        try
        {
            await connection.OpenAsync(cancellationToken);
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Logging.SetMinimumLevel(LogLevel.Warning);
            builder.Services.AddLibrary(options => options.UseSqlite(connection));
            builder.Services.AddAuthentication("Quickstart")
                .AddScheme<AuthenticationSchemeOptions, SampleAuthentication>("Quickstart", _ => { });
            builder.Services.AddAuthorization();
            builder.Services.AddRazorComponents();

            app = builder.Build();
            app.UseExceptionHandler();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseAntiforgery();
            app.MapControllers();
            app.MapRazorComponents<LibraryApp>();

            await app.StartAsync(cancellationToken);
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            LibraryContext db = scope.ServiceProvider.GetRequiredService<LibraryContext>();
            await db.Database.EnsureCreatedAsync(cancellationToken);

            return new QuickstartHost(app, connection);
        }
        catch
        {
            if (app is not null)
                await app.DisposeAsync();

            await connection.DisposeAsync();
            throw;
        }
    }

    public HttpClient CreateClient(string? role = null)
    {
        HttpClient client = _app.GetTestClient();
        if (role is not null)
            client.DefaultRequestHeaders.Add(SampleAuthentication.RoleHeader, role);

        return client;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _app.DisposeAsync();
        }
        finally
        {
            await _connection.DisposeAsync();
        }
    }

    #endregion
}
