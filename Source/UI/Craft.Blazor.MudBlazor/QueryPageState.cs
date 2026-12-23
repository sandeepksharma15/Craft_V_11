using Craft.Blazor.Components;
using Craft.Core.Pagination;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.QuerySpec;
using System.Net;

namespace Craft.Blazor.MudBlazor;

/// <summary>Owns one view's latest query; superseded results cannot replace its state.</summary>
public sealed class QueryPageState<T>(IHttpQueryService<T> service) : IDisposable
{
    private CancellationTokenSource? _pending;
    private bool _disposed;

    public ViewState State { get; private set; } = ViewState.Loading;
    public Page<T>? Page { get; private set; }
    public HttpStatusCode? StatusCode { get; private set; }

    public async Task LoadAsync(QueryRequest query)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancellationTokenSource load = new();
        CancellationTokenSource? previous = _pending;
        _pending = load;
        previous?.Cancel();
        State = ViewState.Loading;
        Page = null;
        StatusCode = null;

        try
        {
            HttpResult<Page<T>> result = await service.SearchAsync(query, load.Token);
            if (!ReferenceEquals(_pending, load)) return;

            StatusCode = result.Response.StatusCode;
            if (result.Outcome.IsFailure)
            {
                State = ViewState.Error;
                return;
            }

            Page = result.Outcome.Value;
            State = Page.Items.Count == 0 ? ViewState.Empty : ViewState.Ready;
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested) { }
        catch (HttpRequestException)
        {
            if (ReferenceEquals(_pending, load)) State = ViewState.Error;
        }
        finally
        {
            if (ReferenceEquals(_pending, load)) _pending = null;
            load.Dispose();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        CancellationTokenSource? pending = _pending;
        _pending = null;
        pending?.Cancel();
        Page = null;
    }
}
