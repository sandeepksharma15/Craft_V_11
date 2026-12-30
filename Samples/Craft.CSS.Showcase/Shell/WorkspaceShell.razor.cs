using Craft.Blazor.CSS;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CraftWorkspace;

public partial class WorkspaceShell
{
    #region Fields

    private readonly CancellationTokenSource _lifetime = new();
    private WorkspaceSnapshot? _data;
    private Destination[] _menu = [];
    private CraftCommand[] _commands = [];
    private string _section = "overview";
    private long? _selected;
    private bool _collapsed;
    private bool _mobileOpen;
    private bool _loaded;
    private bool _busy;
    private string? _notice;
    private string? _error;

    #endregion

    #region Properties

    [Inject] private IConfiguration Configuration { get; set; } = default!;
    [Inject] private ILogger<WorkspaceShell> Logger { get; set; } = default!;
    [Parameter] public bool Demo { get; set; }
    [Parameter] public string? Section { get; set; }
    [Parameter] public long? Order { get; set; }
    [Parameter] public RenderFragment? Account { get; set; }
    [Parameter] public RenderFragment? Overview { get; set; }
    [Parameter] public RenderFragment? HeaderActions { get; set; }

    private Destination? Current => _menu.FirstOrDefault(item => item.Section == _section && item.Section != "administration");
    private string Title => Current?.Title ?? "Unavailable";
    private int Unread => _data!.Inbox.Count(item => !item.Seen);

    #endregion

    #region Methods

    protected override async Task OnParametersSetAsync()
    {
        if (Demo && _loaded)
            return;

        _section = Section ?? "overview";
        _selected = Order;
        await RefreshAsync();
    }

    private void Open(string section, long? order = null)
    {
        _mobileOpen = false;
        if (section == "administration")
        {
            Location.NavigateTo("administration", forceLoad: true);
            return;
        }

        if (Demo)
        {
            _section = section;
            _selected = order;
            _notice = null;
            _error = null;
            return;
        }

        Location.NavigateTo(Location.GetUriWithQueryParameters(new Dictionary<string, object?>
        {
            ["view"] = section,
            ["order"] = order
        }));
    }

    private void BuildCommands(WorkspaceSnapshot data)
    {
        _menu = WorkspaceMenu.Visible(data, Configuration);
        List<CraftCommand> commands = [];
        foreach (Destination destination in _menu)
            commands.Add(new(destination.Title, EventCallback.Factory.Create(this,
                () => Open(destination.Section)), destination.Keywords));

        commands.Add(new("Toggle dark theme", EventCallback.Factory.Create(this,
            () => SetDarkAsync(!data.Appearance.Dark)), "appearance light"));
        foreach (WorkOrder order in data.Orders)
            commands.Add(new($"#{order.Number} · {order.Subject}", EventCallback.Factory.Create(this,
                () => Open("orders", order.Number)), order.Team));

        _commands = commands.ToArray();
    }

    private Task SetDarkAsync(bool value)
        => SaveAsync(new SaveAppearance(_data!.Appearance with { Dark = value }));

    private Task SetCompactAsync(bool value)
        => SaveAsync(new SaveAppearance(_data!.Appearance with { Compact = value }));

    private Task ReadAsync() => SaveAsync(new MarkRead(_data!.Inbox.Max(item => item.Id)));

    private Task RefreshAsync() => UpdateAsync(null);

    private Task SaveAsync(WorkspaceChange change) => UpdateAsync(change);

    private async Task UpdateAsync(WorkspaceChange? change)
    {
        if (_busy)
            return;

        _busy = true;
        _error = null;
        _notice = null;
        try
        {
            if (change is not null)
            {
                if (await Store.ApplyAsync(change, _lifetime.Token))
                {
                    _notice = change is MarkRead ? "Notifications read." : "Changes saved.";
                    _selected = null;
                }
                else
                    _error = "Changes were not saved. Check your access and the latest values.";
            }

            _data = await Store.LoadAsync(_lifetime.Token);
            if (_data is not null)
                BuildCommands(_data);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Logger.LogError("Workspace operation failed ({Type})", exception.GetType().Name);
            _data = null;
            _error = "The workspace could not be loaded. Reload the page to retry.";
        }
        finally
        {
            _loaded = true;
            _busy = false;
        }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    #endregion
}
