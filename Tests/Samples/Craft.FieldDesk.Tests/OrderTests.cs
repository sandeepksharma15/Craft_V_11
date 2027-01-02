using Craft.Core.Results;
using Craft.FieldDesk.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;

namespace Craft.FieldDesk.Tests;

public sealed class OrderTests : IAsyncLifetime
{
    #region Fields

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"desk-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _app;
    private readonly Member _owner = Staff("requester", Position.Requester);
    private readonly Member _dispatcher = Staff("dispatch", Position.Dispatcher);
    private readonly Member _technician = Staff("tech", Position.Technician);
    private readonly Member _other = Staff("other", Position.Requester);
    private readonly Member _foreign = Staff("foreign", Position.Dispatcher, "south");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    #endregion

    public OrderTests()
    {
        string database = new SqliteConnectionStringBuilder { DataSource = _path, Pooling = false }.ToString();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development").UseSetting("ConnectionStrings:FieldDesk", database));
    }

    public async ValueTask InitializeAsync()
    {
        await using AsyncServiceScope scope = _app.Services.CreateAsyncScope();
        DeskDb db = scope.ServiceProvider.GetRequiredService<DeskDb>();
        Assert.Equal(_path, db.Database.GetDbConnection().DataSource);
        await db.Database.MigrateAsync(Token);
        db.Users.AddRange(_owner, _dispatcher, _technician, _other, _foreign);
        await db.SaveChangesAsync(Token);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        File.Delete(_path);
    }

    [Fact]
    public async Task AnonymousAccessIsChallengedAndSessionPostRequiresAntiforgery()
    {
        using HttpClient client = _app.CreateClient(new() { AllowAutoRedirect = false });
        foreach (string route in new[] { "/", "/orders/1", "/new", "/orders.xlsx" })
        {
            using HttpResponseMessage result = await client.GetAsync(route, Token);
            Assert.True(result.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Unauthorized);
        }
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["username"] = "test", ["password"] = "invalid" });
        using HttpResponseMessage response = await client.PostAsync("/session", form, Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using HttpResponseMessage ready = await client.GetAsync("/health/ready", Token);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task SameSubmissionReturnsOneTicketAndChangedPayloadConflicts()
    {
        RequestForm form = Request();
        await using AsyncServiceScope first = _app.Services.CreateAsyncScope();
        await using AsyncServiceScope second = _app.Services.CreateAsyncScope();
        WorkOrders orders = first.ServiceProvider.GetRequiredService<WorkOrders>();
        WorkOrders retry = second.ServiceProvider.GetRequiredService<WorkOrders>();
        int number = (await orders.SubmitAsync(_owner, form, Token)).Value;
        Assert.Equal(number, (await retry.SubmitAsync(_owner, form, Token)).Value);
        form.Title = "Different request";
        Assert.Equal(ErrorKind.Conflict, (await retry.SubmitAsync(_owner, form, Token)).Errors[0].Kind);
        Assert.Single((await orders.ListAsync(_owner, null, null, 1, Token)).Rows);
        Assert.Single((await orders.FindAsync(_owner, number, Token))!.History);
    }

    [Fact]
    public async Task SiteAndOwnershipApplyToReadsAndCommands()
    {
        await using AsyncServiceScope scope = _app.Services.CreateAsyncScope();
        WorkOrders orders = scope.ServiceProvider.GetRequiredService<WorkOrders>();
        RequestForm form = Request();
        int number = (await orders.SubmitAsync(_owner, form, Token)).Value;
        foreach (Member person in new[] { _foreign, _other, _technician })
        {
            Assert.Null(await orders.FindAsync(person, number, Token));
            Assert.Empty((await orders.ListAsync(person, null, null, 1, Token)).Rows);
            Assert.True((await orders.DecideAsync(person, number, Assign(), Token)).IsFailure);
        }

        form.Dispatcher = _foreign.Id;
        Assert.True((await orders.SubmitAsync(_owner, form, Token)).IsFailure);
        form = Request();
        form.Priority = "invalid";
        Assert.True((await orders.SubmitAsync(_owner, form, Token)).IsFailure);
        DecisionForm invalid = Assign();
        invalid.Technician = _other.Id;
        Assert.True((await orders.DecideAsync(_dispatcher, number, invalid, Token)).IsFailure);
        invalid.Action = "Decline";
        invalid.Note = " ";
        Assert.True((await orders.DecideAsync(_dispatcher, number, invalid, Token)).IsFailure);
        invalid.Note = "Duplicate job";
        Assert.True((await orders.DecideAsync(_dispatcher, number, invalid, Token)).IsSuccess);
        Assert.Equal("Declined", (await orders.FindAsync(_owner, number, Token))!.Ticket.State);
    }

    [Fact]
    public async Task AssignmentAndResolutionKeepOneHistoryAndRejectStaleEdits()
    {
        await using AsyncServiceScope scope = _app.Services.CreateAsyncScope();
        WorkOrders orders = scope.ServiceProvider.GetRequiredService<WorkOrders>();
        int number = (await orders.SubmitAsync(_owner, Request(), Token)).Value;
        Assert.True((await orders.DecideAsync(_dispatcher, number, Assign(), Token)).IsSuccess);
        DecisionForm close = new() { Revision = 1, Action = "Resolve", Note = "Replaced cable" };
        Assert.Equal(ErrorKind.Conflict, (await orders.DecideAsync(_technician, number, close, Token)).Errors[0].Kind);
        close.Revision = 2;
        Assert.True((await orders.DecideAsync(_technician, number, close, Token)).IsSuccess);
        Assert.True((await orders.DecideAsync(_technician, number, close, Token)).IsFailure);

        TicketView view = (await orders.FindAsync(_owner, number, Token))!;
        Assert.Equal(["Submitted", "Assigned", "Resolved"], view.History.Select(entry => entry.State));
        Assert.Equal(close.Note, view.History[^1].Reason);
        Assert.Single((await orders.ListAsync(_technician, "Resolved", "WING", 1, Token)).Rows);
        Assert.Empty((await orders.ListAsync(_dispatcher, "Assigned", null, 1, Token)).Rows);
    }

    private static Member Staff(string name, Position position, string site = "north")
        => new() { UserName = name, Site = site, Position = position };

    private RequestForm Request() => new()
    {
        Key = Guid.NewGuid(),
        Title = "Failed lamp",
        Location = "West wing",
        Details = "Lights went out",
        Dispatcher = _dispatcher.Id
    };

    private DecisionForm Assign() => new()
    {
        Revision = 1,
        Action = "Assign",
        Note = "Inspect wiring",
        Technician = _technician.Id
    };
}
