@namespace CraftModules.__Entity__
@using Craft.Blazor.Application
@using Craft.Blazor.CSS
@using Craft.Core.Pagination
@using System.Security.Claims
@using Microsoft.AspNetCore.Components
@implements IDisposable
@inject __Entity__Service Records
@inject WorkspaceEdits Edits

@if (_error is not null)
{
    <p role="alert">@_error</p>
}
<CrudPage @key="_generation" TEntity="__Entity__Dto" TDraft="__Entity__Draft" Title="__Entity__ records"
          ItemKey="row => row.Id" Provider="ReadAsync" ViewScope="@Scope"
          Draft="_draft" DraftKey="@DraftKey" Save="SaveAsync" Cancel="Cancel" Actions="Actions"
          Delete="Delete" DeletePrompt="Delete this __Entity__?" Edit="EditAction"
          EditorTitle='@(_original is null ? "New __Entity__" : $"Edit __Entity__ #{_original.Id}")'
          DetailsTitle="__Entity__ details" Lookup="LookupAsync" LookupLabel='row => $"#{row.Id} · {row.__Label__}"'>
    <Details Context="row">
        <dl>
__Details__
        </dl>
    </Details>
    <Columns>
__Columns__
    </Columns>
</CrudPage>

@code {
__Auth__    [CascadingParameter] public WorkspaceContext Context { get; set; } = default!;

    private readonly CancellationTokenSource _lifetime = new();
    private __Entity__Dto? _original;
    private __Entity__Draft? _draft;
    private string? _error;
    private int _generation;

    private string Scope => $"__Key__:{Context.Data.PreferenceScope}";
    private string DraftKey => $"{Scope}:{_original?.Id ?? 0}:{_original?.Revision ?? 0}";
    private bool CanWrite => Context.Data.Can("__Key__.write");
    private ApplicationAction[] Actions => [new("New __Entity__", EventCallback.Factory.Create(this, () => Edit(null)), "__Key__.write")];
    private EventCallback<__Entity__Dto> EditAction => CanWrite
        ? EventCallback.Factory.Create<__Entity__Dto>(this, Edit) : default;
    private EventCallback<__Entity__Draft> Delete => CanWrite && _original is not null
        ? EventCallback.Factory.Create<__Entity__Draft>(this, () => CommitAsync(null)) : default;

    private __Principal__

    private async Task<Page<__Entity__Dto>> ReadAsync(GridRequest request, CancellationToken token)
        => await Records.ListAsync(await UserAsync(), request, token);

    private async Task<IReadOnlyList<__Entity__Dto>> LookupAsync(string term, CancellationToken token)
        => (await ReadAsync(new GridRequest(1, 10, term, [], new Dictionary<string, string>(), []), token)).Items;

    private void Edit(__Entity__Dto? row)
    {
        if (!CanWrite)
            return;

        _error = null;
        _original = row;
        _draft = row?.Edit() ?? new __Entity__Draft();
    }

    private void Cancel()
    {
        _error = null;
        _original = null;
        _draft = null;
    }

    private Task SaveAsync(__Entity__Draft draft) => CommitAsync(draft);

    private async Task CommitAsync(__Entity__Draft? draft)
    {
        if (!CanWrite || !await Records.SaveAsync(await UserAsync(), _original?.Id ?? 0, _original?.Revision ?? 0,
            draft, _lifetime.Token))
        {
            _error = "Changes were not saved. Check access and refresh the record before retrying.";
            return;
        }

        await Edits.DiscardAsync();
        Cancel();
        _generation++;
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
