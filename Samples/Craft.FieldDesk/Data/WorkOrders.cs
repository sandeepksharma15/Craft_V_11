using Craft.Idempotency;
using System.Globalization;
using System.Text.Json;
using Craft.Core.Results;
using Craft.Reporting;
using Craft.Workflow;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace Craft.FieldDesk.Data;

public sealed class RequestForm
{
    public Guid Key { get; set; }

    [Required, StringLength(100)]
    public string Title { get; set; } = "";

    [Required, StringLength(80)]
    public string Location { get; set; } = "";

    [Required, StringLength(1500)]
    public string Details { get; set; } = "";

    [Required, AllowedValues("Normal", "Urgent")]
    public string Priority { get; set; } = "Normal";

    [Required]
    public string Dispatcher { get; set; } = "";
}

public sealed class DecisionForm
{
    public int Revision { get; set; }
    public string? Technician { get; set; }

    [Required]
    public string Action { get; set; } = "";

    [Required, StringLength(1000)]
    public string Note { get; set; } = "";
}

public sealed record QueuePage(Ticket[] Rows, Dictionary<string, int> Counts, bool More);
public sealed record Person(string Id, string Name);
public sealed record TicketView(Ticket Ticket, WorkflowEntry[] History, Dictionary<string, string> Names);

public sealed class WorkOrders(DeskDb db, IDbContextFactory<DeskDb> factory, TimeProvider clock)
{
    #region Fields

    public const int PageSize = 12;
    public static IReadOnlyList<string> States { get; } = ["Submitted", "Assigned", "Resolved", "Declined"];

    private static readonly WorkflowDefinition Policy = new("maintenance", 1, "Submitted", "Requester",
        [new("Submitted", "Dispatcher"), new("Assigned", "Technician"), new("Resolved"), new("Declined")],
        [new("Submitted", "Assign", "Assigned", true), new("Submitted", "Decline", "Declined", true),
         new("Assigned", "Resolve", "Resolved", true)]);

    #endregion

    #region Queries

    public Task<Person[]> StaffAsync(Member member, Position role, CancellationToken token)
        => db.Users.AsNoTracking().Where(user => user.Site == member.Site && user.Position == role)
            .OrderBy(user => user.UserName).Select(user => new Person(user.Id, user.UserName!)).ToArrayAsync(token);

    public async Task<QueuePage> ListAsync(Member member, string? state, string? query, int page, CancellationToken token)
    {
        IQueryable<Ticket> visible = Visible(member);
        Dictionary<string, int> counts = await visible.GroupBy(ticket => ticket.State)
            .Select(group => new { State = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.State, item => item.Count, token);
        Ticket[] rows = await Filter(member, state, query).Skip((Math.Clamp(page, 1, 1000000) - 1) * PageSize)
            .Take(PageSize + 1).ToArrayAsync(token);
        return new([.. rows.Take(PageSize)], counts, rows.Length > PageSize);
    }

    public async Task<TicketView?> FindAsync(Member member, int number, CancellationToken token)
    {
        Ticket? ticket = await Visible(member).SingleOrDefaultAsync(row => row.Number == number, token);
        if (ticket is null)
            return null;

        WorkflowEntry[] history = await HistoryAsync(ticket, token);
        string?[] ids = [.. history.SelectMany(entry => new[] { entry.Actor, entry.Assignee })];
        Dictionary<string, string> names = await db.Users.AsNoTracking()
            .Where(user => user.Site == member.Site && ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.UserName!, token);
        return new(ticket, history, names);
    }

    public async Task<ReportFile?> ExportAsync(Member member, string? state, string? query, CancellationToken token)
    {
        Ticket[] rows = await Filter(member, state, query).Take(501).ToArrayAsync(token);
        if (rows.Length > 500)
            return null;

        ReportDefinition<Ticket> report = new("FieldDesk work orders",
            [new("Number", row => row.Number), new("Request", row => row.Title), new("Location", row => row.Location),
             new("Priority", row => row.Priority), new("Status", row => row.State),
             new("Updated UTC", row => row.UpdatedUtc.ToString("u"))]);
        return new ReportWriter().Write(report.Run(rows, maxRecords: 500, cancellationToken: token), ReportFormat.Excel, token);
    }

    private IQueryable<Ticket> Visible(Member member)
    {
        IQueryable<Ticket> site = db.Tickets.AsNoTracking().Where(row => row.Site == member.Site);
        return member.Position switch
        {
            Position.Requester => site.Where(row => row.Requester == member.Id),
            Position.Technician => site.Where(row => row.AssignedTo == member.Id),
            Position.Dispatcher => site,
            _ => site.Where(row => false)
        };
    }

    private IQueryable<Ticket> Filter(Member member, string? state, string? query)
    {
        IQueryable<Ticket> rows = Visible(member);
        if (!string.IsNullOrWhiteSpace(state))
            rows = rows.Where(row => row.State == state);
        if (!string.IsNullOrWhiteSpace(query))
        {
            string term = query.Trim().ToLowerInvariant();
            rows = rows.Where(row => row.Title.ToLower().Contains(term) || row.Location.ToLower().Contains(term));
        }
        return rows.OrderByDescending(row => row.Priority == "Urgent")
            .ThenByDescending(row => row.UpdatedUtc).ThenByDescending(row => row.Number);
    }

    private Task<WorkflowEntry[]> HistoryAsync(Ticket ticket, CancellationToken token)
        => db.Events.AsNoTracking().Where(entry => entry.Scope == ticket.Site && entry.Id == ticket.Id)
            .OrderBy(entry => entry.Revision).ToArrayAsync(token);

    #endregion

    #region Commands

    public async Task<Result<int>> SubmitAsync(Member member, RequestForm form, CancellationToken token)
    {
        if (member.Position != Position.Requester)
            return Denied();
        if (form.Key == Guid.Empty || !Validator.TryValidateObject(form, new(form), null, true))
            return Invalid();

        Member? dispatcher = await TargetAsync(member, form.Dispatcher, Position.Dispatcher, token);
        if (dispatcher is null)
            return Invalid();

        await using DeskDb writer = await factory.CreateDbContextAsync(token);
        var store = new IdempotencyStore(writer, clock);
        OperationKey key = new(member.Site, member.Id, "maintenance.submit.v1", form.Key);
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new[]
        {
            form.Title.Trim(), form.Location.Trim(), form.Details.Trim(), form.Priority, dispatcher.Id
        });
        ReceiptResult receipt = await store.ExecuteAsync(key, payload, TimeSpan.FromDays(7), async cancellation =>
        {
            int created = await InsertAsync(writer, member, dispatcher, form, cancellation);
            return created.ToString(CultureInfo.InvariantCulture);
        }, token);

        if (!int.TryParse(receipt.Reference, CultureInfo.InvariantCulture, out int number))
            return Result<int>.Failure(new Error("duplicate", "This form was already submitted with different details. Start a new request.", ErrorKind.Conflict));

        return await Visible(member).AnyAsync(ticket => ticket.Number == number, token)
            ? Result<int>.Success(number) : Denied();
    }

    internal async Task<int> InsertAsync(DeskDb writer, Member member, Member dispatcher, RequestForm form, CancellationToken token)
    {
        WorkflowEntry entry = WorkflowInstance.Start(Policy, member.Actor(), dispatcher.Actor(), clock.GetUtcNow()).Current;
        Ticket ticket = new()
        {
            Id = entry.Id,
            Site = member.Site,
            Requester = member.Id,
            Title = form.Title.Trim(),
            Location = form.Location.Trim(),
            Details = form.Details.Trim(),
            Priority = form.Priority,
            State = entry.State,
            AssignedTo = entry.Assignee,
            Revision = entry.Revision,
            UpdatedUtc = entry.At.UtcDateTime
        };
        writer.Tickets.Add(ticket);
        writer.Events.Add(entry);
        await writer.SaveChangesAsync(token);
        return ticket.Number;
    }

    public async Task<Result<int>> DecideAsync(Member member, int number, DecisionForm form, CancellationToken token)
    {
        Ticket? ticket = await Visible(member).AsTracking().SingleOrDefaultAsync(row => row.Number == number, token);
        if (ticket is null || ticket.AssignedTo != member.Id)
            return Denied();
        if (ticket.Revision != form.Revision)
            return Conflict();
        if (!Validator.TryValidateObject(form, new(form), null, true))
            return Invalid();

        WorkflowInstance workflow = WorkflowInstance.Restore(Policy, await HistoryAsync(ticket, token));
        if (workflow.Current.Revision != ticket.Revision)
            return Conflict();

        Member? next = null;
        if (ticket.State == "Submitted" && member.Position == Position.Dispatcher)
        {
            if (form.Action == "Assign")
            {
                next = await TargetAsync(member, form.Technician, Position.Technician, token);
                if (next is null)
                    return Invalid();
            }
            else if (form.Action != "Decline")
                return Invalid();
        }
        else if (ticket.State != "Assigned" || member.Position != Position.Technician || form.Action != "Resolve")
            return Denied();

        WorkflowEntry entry = workflow.Decide(member.Actor(), form.Action, clock.GetUtcNow(), next?.Actor(), form.Note.Trim()).Current;
        ticket.State = entry.State;
        ticket.AssignedTo = entry.Assignee ?? member.Id;
        ticket.Revision = entry.Revision;
        ticket.UpdatedUtc = entry.At.UtcDateTime;
        db.Events.Add(entry);
        try
        {
            await db.SaveChangesAsync(token);
            return Result<int>.Success(number);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict();
        }
        catch (DbUpdateException error) when (error.InnerException is SqliteException { SqliteExtendedErrorCode: 1555 })
        {
            return Conflict();
        }
    }

    private Task<Member?> TargetAsync(Member member, string? id, Position position, CancellationToken token)
        => db.Users.AsNoTracking().SingleOrDefaultAsync(user =>
            user.Site == member.Site && user.Id == id && user.Position == position, token);

    private static Result<int> Invalid() => Result<int>.Failure(new Error("invalid", "Check the fields and select an available team member.", ErrorKind.Validation));
    private static Result<int> Denied() => Result<int>.Failure(new Error("denied", "This action is no longer available.", ErrorKind.Forbidden));
    private static Result<int> Conflict() => Result<int>.Failure(new Error("stale", "Another user updated this order. Reload before deciding.", ErrorKind.Conflict));

    #endregion
}
