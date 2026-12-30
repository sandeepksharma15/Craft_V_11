using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Craft.Blazor.CSS;

public abstract class CraftNavigationBase : CraftComponentBase, IAsyncDisposable
{
    private readonly string _id = $"craft-{Guid.NewGuid():N}";
    private DotNetObjectReference<CraftNavigationBase>? _receiver;
    private IJSObjectReference? _controller;
    private bool _disposed;
    private bool? _applied;

    [Inject] private IJSRuntime JS { get; set; } = default!;
    protected override bool RequiresElementReference => true;
    protected string RootId => string.IsNullOrWhiteSpace(Id) ? _id : Id;
    protected abstract string Behavior { get; }
    protected virtual bool? RequestedOpen => null;
    protected virtual bool RequiresReceiver => RequestedOpen.HasValue;

    protected override void ConfigureRootAttributes(Dictionary<string, object> attributes)
        => attributes["id"] = RootId;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (string.IsNullOrEmpty(Behavior))
                return;

            if (firstRender)
            {
                await using IJSObjectReference module = await JS.InvokeAsync<IJSObjectReference>(
                    "import", "./_content/Craft.Blazor.CSS/navigation.js");

                if (_disposed)
                    return;

                if (RequiresReceiver)
                    _receiver = DotNetObjectReference.Create(this);

                _controller = await module.InvokeAsync<IJSObjectReference>("attach", RootElement, Behavior, _receiver);

                if (_disposed)
                {
                    await DisposeAsync();
                    return;
                }
            }

            if (_controller is not null && RequestedOpen is bool open && _applied != open)
            {
                _applied = open;
                await _controller.InvokeVoidAsync("setOpen", open);
            }
        }
        catch (JSDisconnectedException)
        {
            // The browser has left the circuit.
        }
    }

    [JSInvokable]
    public Task NotifyOpenAsync(bool open)
    {
        if (_disposed || _applied == open)
            return Task.CompletedTask;

        _applied = open;
        return OnOpenChangedAsync(open);
    }

    protected virtual Task OnOpenChangedAsync(bool open) => Task.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        try
        {
            if (_controller is not null)
            {
                await _controller.InvokeVoidAsync("dispose");
                await _controller.DisposeAsync();
                _controller = null;
            }
        }
        catch (JSDisconnectedException)
        {
            // Interactive Server may already have disconnected.
        }
        finally
        {
            _receiver?.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
