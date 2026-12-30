using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public sealed record CraftNotification(Guid Id, string Message, CraftTone Tone)
{
    public EventCallback Undo { get; init; }
}

/// <summary>Register per user circuit. Retains the five most recent undismissed messages.</summary>
public sealed class CraftNotificationService
{
    private readonly List<CraftNotification> _items = [];
    private readonly Lock _gate = new();

    internal event Action? Changed;

    public IReadOnlyList<CraftNotification> Items
    {
        get
        {
            lock (_gate)
                return _items.ToArray();
        }
    }

    public Guid Show(string message, CraftTone tone = CraftTone.Info)
        => Show(message, tone, default);

    public Guid Show(string message, CraftTone tone, EventCallback undo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        CraftNotification notification = new(Guid.NewGuid(), message, tone) { Undo = undo };

        lock (_gate)
        {
            if (_items.Count == 5)
                _items.RemoveAt(0);

            _items.Add(notification);
        }

        Changed?.Invoke();
        return notification.Id;
    }

    public async Task UndoAsync(Guid id)
    {
        CraftNotification? notice;
        lock (_gate)
        {
            notice = _items.Find(item => item.Id == id);
            if (notice is null || !notice.Undo.HasDelegate)
                return;

            _items.Remove(notice);
        }

        Changed?.Invoke();
        await notice.Undo.InvokeAsync();
    }

    public void Dismiss(Guid id)
    {
        lock (_gate)
        {
            if (_items.RemoveAll(item => item.Id == id) == 0)
                return;
        }

        Changed?.Invoke();
    }

    public void Clear()
    {
        lock (_gate)
            _items.Clear();

        Changed?.Invoke();
    }
}
