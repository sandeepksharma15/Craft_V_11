using Craft.HttpServices.Models;

namespace Craft.Catalog.Interactive.Security;

/// <summary>Per interactive island; all calls are owned by its renderer synchronization context.</summary>
public sealed class BrowserAccessState(IBrowserAccessService service, string session, string tenant) : IDisposable
{
    private CancellationTokenSource? _pending;
    private bool _disposed;

    public BrowserAccessSnapshot? Current { get; private set; }

    public async Task<HttpResult<BrowserAccessSnapshot>?> RefreshAsync(CancellationToken cancellationToken, bool preserveCurrent = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        BrowserAccessSnapshot? previous = preserveCurrent ? Current : null;
        Clear();
        Current = previous;

        using CancellationTokenSource load = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pending = load;
        try
        {
            HttpResult<BrowserAccessSnapshot> result = await service.GetAccessAsync(load.Token);
            if (!ReferenceEquals(_pending, load) || load.IsCancellationRequested)
                return null;

            Current = null;
            if (result.Outcome.IsSuccess)
            {
                BrowserAccessSnapshot access = result.Outcome.Value;
                if (access.Session == session && access.Tenant == tenant && !string.IsNullOrWhiteSpace(access.UserId)
                    && (previous is null || access.UserId == previous.UserId)
                    && access.Roles is not null && access.Permissions is not null
                    && !string.IsNullOrWhiteSpace(access.AntiforgeryToken))
                    Current = access;
            }

            return result;
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
            if (ReferenceEquals(_pending, load))
                Current = null;
            return null;
        }
        catch
        {
            if (ReferenceEquals(_pending, load))
                Current = null;
            throw;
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
