using Craft.Blazor.CSS;
using Craft.Core.Pagination;
using Craft.Blazor.Application;
using System.ComponentModel.DataAnnotations;

namespace CraftWorkspace;

public sealed record WorkOrder(long Number, string Subject, string Team, bool Completed, long Revision);

public sealed record SaveOrder(WorkOrder Value) : EditorChange;

public sealed class OrderDraft
{
    public static IReadOnlyList<string> Teams { get; } = ["Facilities", "Operations", "Technology"];

    [Display(AutoGenerateField = true, Order = 1)]
    [Required, StringLength(100, MinimumLength = 3)]
    public string? Subject { get; set; }

    [Display(AutoGenerateField = true, Order = 2)]
    [Required, AllowedValues("Facilities", "Operations", "Technology")]
    public string Team { get; set; } = Teams[0];

    public static bool Valid(WorkOrder order)
        => order.Subject.Trim().Length is >= 3 and <= 100 && Teams.Contains(order.Team);
}

public sealed record DeleteOrder(long Number, long Revision) : EditorChange;

public sealed record OrderKey(long Number, long Revision);

public sealed record CompleteOrders(OrderKey[] Keys) : WorkspaceChange
{
    public bool Valid => Keys.Length is > 0 and <= 100 && Keys.All(key => key.Number > 0 && key.Revision > 0)
        && Keys.Select(key => key.Number).Distinct().Count() == Keys.Length;
}

public interface IOrderStore : IWorkspaceStore
{
    OrderFeatures Features { get; }
    Task<WorkOrder[]> ReportAsync(bool? completed, int limit, CancellationToken token);

    Task<Page<WorkOrder>> ReadAsync(GridRequest request, CancellationToken token);
    Task<WorkOrder?> FindAsync(long number, CancellationToken token);
}

public sealed class WorkModule : IApplicationModule
{
    public void Register(Craft.Blazor.Application.ApplicationBuilder builder)
        => builder.AddPage<OrderBook>("orders", "Work", "Work orders", "tasks grid", "workspace.use")
            .AddPage<WorkspaceSearch>("search", "Work", "Workspace search", "find guides documents", "workspace.use")
            .AddPage<WorkspaceAssistant>("assistant", "Work", "Assistant", "ask guides chat", "workspace.use")
            .AddCommand(new WorkspaceCommand("Toggle density", "Alt+Shift+d",
                data => new SaveAppearance(data.Appearance with { Compact = !data.Appearance.Compact }),
                "workspace.use", "compact layout"));

    public static WorkspaceSnapshot Summarize(WorkspaceSnapshot snapshot, IEnumerable<WorkOrder> recent, long open, long total)
        => snapshot with
        {
            Metrics = [new("Open orders", open), new("Completed", total - open)],
            Links = recent.Select(order => new WorkspaceLink("orders", order.Number, $"#{order.Number} · {order.Subject}",
                $"{order.Team} · {(order.Completed ? "Complete" : "Open")}")).ToArray()
        };

    public static IQueryable<WorkOrder> Filter(IQueryable<WorkOrder> orders, GridRequest request)
    {
        if (request.Filters.Count != 0 || request.Conditions.Count != 0)
            throw new NotSupportedException("Only text search is enabled.");

        string term = request.Search.Trim().ToLowerInvariant();
        return term.Length == 0 ? orders : orders.Where(order =>
            order.Subject.ToLower().Contains(term) || order.Team.ToLower().Contains(term));
    }

    public static IQueryable<WorkOrder> Window(IQueryable<WorkOrder> orders, GridRequest request, PageInfo page)
    {
        var query = new GridQuery<WorkOrder>(orders);
        foreach (GridSort sort in request.Sort)
        {
            switch (sort.Field)
            {
                case nameof(WorkOrder.Number):
                    query.Sort(order => order.Number, sort.Descending);
                    break;
                case nameof(WorkOrder.Subject):
                    query.Sort(order => order.Subject, sort.Descending);
                    break;
                case nameof(WorkOrder.Team):
                    query.Sort(order => order.Team, sort.Descending);
                    break;
                case nameof(WorkOrder.Completed):
                    query.Sort(order => order.Completed, sort.Descending);
                    break;
                default:
                    throw new NotSupportedException("Unsupported sort field.");
            }
        }

        query.Sort(order => order.Number, descending: true);
        return query.Window(page);
    }
}
