namespace CraftWorkspace;

// Circuit-local data for the public gallery and anonymous starters.
public sealed class DemoWorkspace : IWorkspaceStore
{
    private WorkspaceSnapshot _state = new(
        new WorkspaceSettings("Fieldwork", "The east entrance is closed for maintenance this week."),
        new Appearance(),
        [
            new(104, "Replace the reception scanner", "Technology", false, 1),
            new(103, "Schedule the quarterly safety check", "Operations", false, 1),
            new(102, "Repair a locker in the west wing", "Facilities", true, 1),
            new(101, "Prepare the training room", "Facilities", true, 1)
        ],
        [new(2, "Work order #104 created", false), new(1, "Work order #102 completed", false)], true, false);

    public Task<WorkspaceSnapshot?> LoadAsync(CancellationToken token)
        => Task.FromResult<WorkspaceSnapshot?>(_state);

    public Task<bool> ApplyAsync(WorkspaceChange change, CancellationToken token)
    {
        switch (change)
        {
            case SaveAppearance preferences:
                _state = _state with { Appearance = preferences.Value };
                break;
            case SaveSettings configuration when SettingsDraft.Valid(configuration.Value):
                _state = _state with { Settings = configuration.Value };
                break;
            case MarkRead read:
                _state = _state with
                {
                    Inbox = _state.Inbox.Select(item => item.Id <= read.Through ? item with { Seen = true } : item).ToArray()
                };
                break;
            case SaveOrder save when OrderDraft.Valid(save.Value):
                WorkOrder order = save.Value;
                bool create = order.Number == 0;
                if (create && !_state.Settings.Intake)
                    return Task.FromResult(false);

                if (create)
                    order = order with { Number = _state.Orders.Max(item => item.Number) + 1 };

                string action = create ? "created" : order.Completed ? "completed" : "updated";
                var notice = new InboxItem(_state.Inbox[0].Id + 1, $"Work order #{order.Number} {action}", false);
                _state = _state with
                {
                    Orders = [order, .. _state.Orders.Where(item => item.Number != order.Number)],
                    Inbox = [notice, .. _state.Inbox]
                };
                break;
            default:
                return Task.FromResult(false);
        }

        return Task.FromResult(true);
    }
}
