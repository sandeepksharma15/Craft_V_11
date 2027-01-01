using Craft.Blazor.Application;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;

namespace CraftWorkspace;

// Circuit-local data for the public gallery and anonymous starters.
public sealed class DemoWorkspace(WorkspaceDefaults defaults, Microsoft.Extensions.Configuration.IConfiguration configurationRoot) : IOrderStore
{
    private readonly Dictionary<string, FeatureLimit> _limits = [];

    public OrderFeatures Features => OrderFeatures.Resolve(configurationRoot, "application", "preview",
        _state.Can("workspace.use"), _limits.Values.ToArray());

    private WorkspaceSnapshot _state = new(
        defaults.CreateSettings("Fieldwork") with
        {
            Announcement = defaults.Announcement.Length == 0
                ? "The east entrance is closed for maintenance this week." : defaults.Announcement
        },
        new Appearance(),
        [new(2, "Work order #104 created", false), new(1, "Work order #102 completed", false)], ["workspace.use", "workspace.configure",
            .. CraftModules.ModuleHost.Items.SelectMany(module => new[] { module.Read, module.Write })])
    {
        PreferenceScope = "preview"
    };

    private long _lastNumber = 104;
    private WorkOrder[] _orders =
        [
            new(104, "Replace the reception scanner", "Technology", false, 1),
            new(103, "Schedule the quarterly safety check", "Operations", false, 1),
            new(102, "Repair a locker in the west wing", "Facilities", true, 1),
            new(101, "Prepare the training room", "Facilities", true, 1)
        ];

    public Task<WorkspaceSnapshot?> LoadAsync(CancellationToken token)
        => Task.FromResult<WorkspaceSnapshot?>(WorkModule.Summarize(_state, _orders.Take(25),
            _orders.Count(order => !order.Completed), _orders.Length));

    public Task<WorkOrder[]> ReportAsync(bool? completed, int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(_orders.Where(item => completed is null || item.Completed == completed)
            .OrderByDescending(item => item.Number).Take(limit).ToArray());
    }

    public Task<WorkOrder?> FindAsync(long number, CancellationToken token)
        => Task.FromResult(_orders.FirstOrDefault(order => order.Number == number));

    public Task<Page<WorkOrder>> ReadAsync(GridRequest request, CancellationToken token)
    {
        IQueryable<WorkOrder> orders = WorkModule.Filter(_orders.AsQueryable(), request);
        var page = new PageInfo(request.Page, request.PageSize, orders.LongCount());
        return Task.FromResult(new Page<WorkOrder>(WorkModule.Window(orders, request, page).ToArray(), page));
    }

    public Task<bool> ApplyAsync(WorkspaceChange change, CancellationToken token)
    {
        switch (change)
        {
            case SetFeatureLimit update when _state.Can("workspace.configure") && Features.Accepts(update.Value):
                _limits[update.Value.Code] = update.Value with { Revision = update.Value.Revision + 1 };
                break;
            case SaveAppearance preferences when defaults.Allows(preferences.Value.Language):
                _state = _state with { Appearance = preferences.Value };
                break;
            case SaveSettings configuration when SettingsDraft.Valid(configuration.Value)
                && defaults.Allows(configuration.Value.Language) && configuration.Value.Revision == _state.Settings.Revision:
                _state = _state with { Settings = configuration.Value with { Revision = configuration.Value.Revision + 1 } };
                break;
            case MarkRead read:
                _state = _state with
                {
                    Inbox = _state.Inbox.Select(item => item.Id <= read.Through ? item with { Seen = true } : item).ToArray()
                };
                break;
            case CompleteOrders batch when batch.Valid && Features.Batch.Decision.Available:
                if (!batch.Keys.All(key => _orders.Any(item => item.Number == key.Number && item.Revision == key.Revision)))
                    return Task.FromResult(false);

                HashSet<long> numbers = batch.Keys.Select(key => key.Number).ToHashSet();
                _orders = _orders.Select(item => numbers.Contains(item.Number)
                    ? item with { Completed = true, Revision = item.Revision + 1 } : item).ToArray();
                string message = $"Completed {numbers.Count} selected work orders.";
                _state = _state with { Inbox = [new(_state.Inbox[0].Id + 1, message, false), .. _state.Inbox] };
                break;
            case DeleteOrder delete when _orders.Any(item => item.Number == delete.Number && item.Revision == delete.Revision):
                _orders = _orders.Where(item => item.Number != delete.Number).ToArray();
                _state = _state with { Inbox = [new(_state.Inbox[0].Id + 1, $"Work order #{delete.Number} deleted", false), .. _state.Inbox] };
                break;
            case SaveOrder save when OrderDraft.Valid(save.Value):
                WorkOrder order = save.Value;
                bool create = order.Number == 0;
                if (create && (!_state.Settings.Intake || !Features.Create.Decision.Available))
                    return Task.FromResult(false);

                if (create)
                    order = order with { Number = ++_lastNumber };

                else if (!_orders.Any(item => item.Number == order.Number && item.Revision == order.Revision))
                    return Task.FromResult(false);

                order = order with { Revision = order.Revision + 1 };
                _orders = [order, .. _orders.Where(item => item.Number != order.Number)];
                string action = create ? "created" : order.Completed ? "completed" : "updated";
                var notice = new InboxItem(_state.Inbox[0].Id + 1, $"Work order #{order.Number} {action}", false);
                _state = _state with
                {
                    Inbox = [notice, .. _state.Inbox]
                };
                break;
            default:
                return Task.FromResult(false);
        }

        return Task.FromResult(true);
    }
}
