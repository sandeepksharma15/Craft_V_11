namespace Craft.Blazor.CSS;

public sealed record CraftCommand(string Label, Func<Task> Execute, string? Keywords = null, bool Disabled = false);
