using Craft.Blazor.CSS;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Craft.Blazor.Application;

public partial class WorkspaceShell
{
    #region Fields

    private readonly CancellationTokenSource _lifetime = new();
    private bool _olderInbox;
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
    [Parameter] public string? IntakeLabel { get; set; }
    [Parameter] public string? Section { get; set; }
    [Parameter] public long? Order { get; set; }
    [Parameter] public RenderFragment? Account { get; set; }
    [Parameter] public RenderFragment? Overview { get; set; }
    [Parameter] public RenderFragment<WorkspaceContext>? AdditionalSettings { get; set; }
    [Parameter] public RenderFragment? HeaderActions { get; set; }

    private Destination? Current => _menu.FirstOrDefault(item => item.Section == _section && item.Href is null);
    private string Title => Current?.Title ?? Text["Unavailable"];
    private long Unread => _data!.UnreadCount;

    #endregion

    #region Methods

    protected override async Task OnParametersSetAsync()
    {
        if (Demo && _loaded)
            return;

        _section = Section ?? "overview";
        _selected = Order;
        await UpdateAsync(null);
    }

    private Task<bool> MayLeaveAsync() => Edits.MayLeaveAsync(JS);

    private async Task RunAsync(WorkspaceCommand command)
    {
        if (_data is not null && _data.Can(command.Permission) && !_busy && await MayLeaveAsync())
            await SaveAsync(command.Create(_data));
    }

    private async Task OpenAsync(string section, long? order = null)
    {
        if (Demo && !await MayLeaveAsync())
            return;

        _mobileOpen = false;
        if (_menu.FirstOrDefault(item => item.Section == section)?.Href is string href)
        {
            Location.NavigateTo(href, forceLoad: true);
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
        _menu = Menu.Visible(data, Configuration, Text);
        List<CraftCommand> commands = [];
        foreach (Destination destination in _menu)
            commands.Add(new(destination.Title, EventCallback.Factory.Create(this,
                () => OpenAsync(destination.Section)), destination.Keywords));

        foreach (WorkspaceCommand command in Menu.Commands(data))
            commands.Add(new(Text[command.Title], EventCallback.Factory.Create(this, () => RunAsync(command)),
                $"{command.Keywords} {command.Shortcut}"));

        commands.Add(new(Text["Toggle dark theme"], EventCallback.Factory.Create(this,
            ToggleThemeAsync), "appearance light"));
        foreach (WorkspaceLink link in VisibleLinks)
            commands.Add(new(link.Label, EventCallback.Factory.Create(this,
                () => OpenAsync(link.Section, link.Id)), link.Detail));

        _commands = commands.ToArray();
    }

    private IEnumerable<WorkspaceLink> VisibleLinks
        => _data!.Links.Where(link => _menu.Any(page => page.Section == link.Section && page.Component is not null));

    private async Task ToggleLanguage()
    {
        if (_busy || !await MayLeaveAsync())
            return;

        string language = Text.Direction == "rtl" ? "en-US" : "ar-EG";
        await UpdateAsync(new SaveAppearance(_data!.Appearance with { Language = language }), notify: false);
    }

    private Task SetLanguageAsync(string? language)
        => SaveAsync(new SaveAppearance(_data!.Appearance with { Language = language }));

    private Task SetDarkAsync(bool value)
        => SaveAsync(new SaveAppearance(_data!.Appearance with { Dark = value }));

    private Task SetCompactAsync(bool value)
        => SaveAsync(new SaveAppearance(_data!.Appearance with { Compact = value }));

    private Task ReadAsync() => SaveAsync(new MarkRead(_data!.Window?.Through ?? _data.Inbox.Max(item => item.Id)));

    private async Task ToggleThemeAsync()
    {
        if (await MayLeaveAsync())
            await SetDarkAsync(!_data!.Appearance.Dark);
    }

    private async Task RefreshAsync()
    {
        if (await MayLeaveAsync())
            await UpdateAsync(null);
    }

    private Task SaveAsync(WorkspaceChange change) => UpdateAsync(change);

    private Task OlderAsync() => UpdateAsync(null, _data?.Window?.OlderThan);

    private Task LatestAsync() => UpdateAsync(null);

    private async Task UpdateAsync(WorkspaceChange? change, long? before = null, bool notify = true)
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
                if (change is MarkRead ? await Store.MarkReadAsync(_data!, _lifetime.Token)
                    : await Store.ApplyAsync(change, _lifetime.Token))
                {
                    if (change is EditorChange)
                        await Edits.DiscardAsync();

                    if (notify)
                        _notice = change is MarkRead ? "Notifications read." : "Changes saved.";

                    _selected = null;
                }
                else
                    _error = Text["Changes were not saved. Check your access and the latest values."];
            }

            _data = await Store.LoadAsync(before, _lifetime.Token);
            _olderInbox = before.HasValue;
            if (_data is not null)
            {
                Text.Apply(_data.Settings, _data.Appearance);
                BuildCommands(_data);
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Logger.LogError("Workspace operation failed ({Type})", exception.GetType().Name);
            _data = null;
            _error = Text["The workspace could not be loaded."];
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
