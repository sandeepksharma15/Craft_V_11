using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.Application;

public sealed record WorkspaceMetric(string Label, long Value);

public sealed record WorkspaceLink(string Section, long Id, string Label, string Detail);

public sealed record InboxWindow(long Through, long Unread, long? OlderThan);

public interface IPagedInboxStore : IWorkspaceStore
{
    Task<WorkspaceSnapshot?> LoadBeforeAsync(long before, CancellationToken token);
}

public sealed record WorkspaceSnapshot(WorkspaceSettings Settings, Appearance Appearance, InboxItem[] Inbox,
    IReadOnlyCollection<string> Permissions)
{
    public InboxWindow? Window { get; init; }

    public long UnreadCount => Window is null ? Inbox.LongCount(item => !item.Seen)
        : Window.Unread + Inbox.LongCount(item => item.Source is not null && !item.Seen);

    public string? PreferenceScope { get; init; }

    public WorkspaceMetric[] Metrics { get; init; } = [];

    public WorkspaceLink[] Links { get; init; } = [];

    public bool Can(string? permission)
        => permission is null || Permissions.Contains(permission, StringComparer.Ordinal);
}

public sealed record WorkspaceContext(WorkspaceSnapshot Data, long? Selected, EventCallback<WorkspaceChange> Save);

public interface INotificationSource
{
    string Name { get; }

    Task<IReadOnlyList<InboxItem>> LoadAsync(CancellationToken token);

    Task MarkReadAsync(long through, CancellationToken token);
}

public sealed class WorkspaceSession(IWorkspaceStore store, IEnumerable<INotificationSource> sources)
{
    private readonly Dictionary<string, INotificationSource> _sources = sources.ToDictionary(source =>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source.Name);
        return source.Name;
    }, StringComparer.Ordinal);

    public Task<WorkspaceSnapshot?> LoadAsync(CancellationToken token) => LoadAsync(null, token);

    public async Task<WorkspaceSnapshot?> LoadAsync(long? before, CancellationToken token)
    {
        WorkspaceSnapshot? data = before.HasValue && store is IPagedInboxStore paged
            ? await paged.LoadBeforeAsync(before.Value, token) : await store.LoadAsync(token);
        if (data is null || _sources.Count == 0)
            return data;

        List<InboxItem> inbox = [.. data.Inbox];
        foreach ((string name, INotificationSource source) in _sources)
        {
            IReadOnlyList<InboxItem> items = await source.LoadAsync(token);
            inbox.AddRange(items.Select(item => item with { Source = name }));
        }

        return data with { Inbox = inbox.ToArray() };
    }

    public Task<bool> ApplyAsync(WorkspaceChange change, CancellationToken token)
        => store.ApplyAsync(change, token);

    public async Task<bool> MarkReadAsync(WorkspaceSnapshot snapshot, CancellationToken token)
    {
        if (snapshot.Window is { Unread: > 0 } window && !await store.ApplyAsync(new MarkRead(window.Through), token))
            return false;

        IEnumerable<InboxItem> unread = snapshot.Inbox.Where(item => !item.Seen &&
            (snapshot.Window is null || item.Source is not null));
        foreach (IGrouping<string?, InboxItem> group in unread.GroupBy(item => item.Source))
        {
            long through = group.Max(item => item.Id);
            if (group.Key is null)
            {
                if (!await store.ApplyAsync(new MarkRead(through), token))
                    return false;
            }
            else
                await _sources[group.Key].MarkReadAsync(through, token);
        }

        return true;
    }
}

public sealed record ApplicationAction(string Label, EventCallback Execute, string? Permission = null, bool Disabled = false);
