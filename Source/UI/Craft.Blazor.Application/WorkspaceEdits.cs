using Microsoft.JSInterop;

namespace Craft.Blazor.Application;

/// <summary>A successful editor mutation clears the associated recovery copy.</summary>
public abstract record EditorChange : WorkspaceChange;

public sealed class WorkspaceEdits
{
    internal Func<Task>? Clear { get; set; }

    public bool Dirty { get; internal set; }

    internal async Task<bool> MayLeaveAsync(IJSRuntime js)
    {
        if (!Dirty)
            return true;

        try
        {
            return await js.InvokeAsync<bool>("confirm", "Leave with unsaved changes?");
        }
        catch (Exception error) when (error is JSException or OperationCanceledException)
        {
            return false;
        }
    }

    public Task DiscardAsync() => Clear?.Invoke() ?? Task.CompletedTask;
}
