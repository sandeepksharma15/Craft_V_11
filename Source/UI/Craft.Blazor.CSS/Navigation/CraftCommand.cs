using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public sealed record CraftCommand(string Label, EventCallback Execute, string? Keywords = null, bool Disabled = false);
