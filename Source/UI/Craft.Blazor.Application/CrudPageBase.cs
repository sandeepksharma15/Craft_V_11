using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.Application;

public abstract class CrudPageBase<TEntity, TDraft> : ComponentBase, IDisposable
    where TEntity : class
    where TDraft : class
{
    private readonly CancellationTokenSource _lifetime = new();

    [CascadingParameter] protected WorkspaceContext Context { get; set; } = default!;
    protected TEntity? Original { get; private set; }
    protected TDraft? Draft { get; private set; }
    protected CancellationToken Lifetime => _lifetime.Token;

    protected abstract TDraft CreateDraft(TEntity? item);
    protected abstract WorkspaceChange CreateSave(TEntity? original, TDraft draft);

    protected void Edit(TEntity? item)
    {
        Original = item;
        Draft = CreateDraft(item);
    }

    protected void Cancel()
    {
        Original = null;
        Draft = null;
    }

    protected Task SaveAsync(TDraft draft)
        => Context.Save.InvokeAsync(CreateSave(Original, draft));

    public virtual void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
