namespace Craft.Blazor.CSS;

public sealed record KanbanColumn(string Key, string Title, int? Limit = null);

public sealed record KanbanMove<TItem>(TItem Item, string From, string To);
