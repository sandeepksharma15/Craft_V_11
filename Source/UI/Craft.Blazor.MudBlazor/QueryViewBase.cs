using Craft.HttpServices.Abstractions;
using Craft.QuerySpec;
using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.MudBlazor;

public abstract class QueryViewBase<T> : ComponentBase, IDisposable
{
    private IHttpQueryService<T>? _service;
    private QueryRequest? _suppliedQuery;
    private QueryRequest _activeQuery = new();

    [Parameter, EditorRequired] public IHttpQueryService<T> Service { get; set; } = default!;
    [Parameter] public QueryRequest Query { get; set; } = new();

    protected QueryPageState<T> View { get; private set; } = default!;

    protected override async Task OnParametersSetAsync()
    {
        ArgumentNullException.ThrowIfNull(Service);
        if (!ReferenceEquals(_service, Service))
        {
            View?.Dispose();
            _service = Service;
            View = new(Service);
            _suppliedQuery = null;
        }

        if (Equals(_suppliedQuery, Query)) return;
        _suppliedQuery = Query;
        _activeQuery = Query;
        await View.LoadAsync(_activeQuery);
    }

    protected Task ChangePageAsync(long page)
    {
        _activeQuery = _activeQuery with { Page = page };
        return View.LoadAsync(_activeQuery);
    }

    public Task ReloadAsync() => InvokeAsync(async () =>
    {
        Task loading = View.LoadAsync(_activeQuery);
        StateHasChanged();
        await loading;
        StateHasChanged();
    });

    public void Dispose() => View?.Dispose();
}
