using Craft.HttpServices.Models;

namespace Craft.Catalog.Interactive.Security;

/// <summary>Per interactive island; all calls are owned by its renderer synchronization context.</summary>
public sealed class BrowserAccessState(IBrowserAccessService service, string session, string tenant) : IDisposable
{
    private CancellationTokenSource? _pending;
    private bool _disposed;

    public BrowserAccessSnapshot? Current { get; private set; }

    public async Task<HttpResult<BrowserAccessSnapshot>?> RefreshAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Clear();

        using CancellationTokenSource load = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pending = load;
        try
        {
            HttpResult<BrowserAccessSnapshot> result = await service.GetAccessAsync(load.Token);
            if (!ReferenceEquals(_pending, load) || load.IsCancellationRequested)
                return null;

            if (result.Outcome.IsSuccess)
            {
                BrowserAccessSnapshot access = result.Outcome.Value;
                if (access.Session == session && access.Tenant == tenant && !string.IsNullOrWhiteSpace(access.UserId)
                    && access.Roles is not null && access.Permissions is not null
                    && !string.IsNullOrWhiteSpace(access.AntiforgeryToken))
                    Current = access;
            }

            return result;
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            if (ReferenceEquals(_pending, load))
                _pending = null;
        }
    }

    public void Clear()
    {
        CancellationTokenSource? previous = _pending;
        _pending = null;
        Current = null;
        previous?.Cancel();
    }

    public void Dispose()
    {
        _disposed = true;
        Clear();
    }
}
