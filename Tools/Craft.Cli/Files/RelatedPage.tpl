@namespace CraftModules.__Entity__
@using Craft.Blazor.Application
@using Craft.Blazor.CSS
@using System.Security.Claims
@using Microsoft.AspNetCore.Components
@using Microsoft.AspNetCore.Components.Web
@inject __Entity__Service Records

<CraftStack>
    @if (_error is not null)
    {
        <p role="alert">@_error</p>
    }
    @if (_draft is not null)
    {
        <WorkspaceEditGuard Dirty="@IsDirty" />
        <CraftPanel>
            <CraftStack>
                <h2>@(_editing is null ? "New" : "Edit") @_table.Name</h2>
                @foreach (Column field in _table.Fields)
                {
                    string title = field.Name + (field.Required ? "" : " (optional)");
                    @if (field.Many)
                    {
                        <fieldset>
                            <legend>@title</legend>
                            @foreach (Entry choice in Active(field.Target!))
                            {
                                string id = choice.Id.ToString();
                                <label><input type="checkbox" checked="@Selected(field).Contains(id)"
                                    @onchange="e => Toggle(field, id, e.Value is true)" /> @choice.Label</label>
                            }
                        </fieldset>
                    }
                    else if (field.Target is not null)
                    {
                        <label>@title
                            <select class="craft-input" required="@field.Required" @bind="_draft[field.Name]">
                                <option value="">Select @field.Target</option>
                                @foreach (Entry choice in Active(field.Target))
                                {
                                    <option value="@choice.Id">@choice.Label</option>
                                }
                            </select>
                        </label>
                    }
                    else
                    {
                        <label>@title
                            <input class="craft-input" type="@(field.Numeric ? "number" : "text")" required="@field.Required"
                                   maxlength="@field.Length" min="@field.Minimum" max="@field.Maximum" @bind:event="oninput" @bind="_draft[field.Name]" />
                        </label>
                        @if (field.Numeric)
                        {
                            <span>Whole numbers from @(field.Minimum ?? int.MinValue) to @(field.Maximum ?? int.MaxValue).</span>
                        }
                        @if (_table.Balance == field.Name)
                        {
                            <span>Use positive amounts for receipts and negative amounts for issues. Zero is invalid.</span>
                        }
                    }
                    @if (field.Target is not null && !Active(field.Target).Any())
                    {
                        <span>No choices available. Add a @field.Target first.</span>
                    }
                }
                <CraftCluster>
                    <CraftButton Disabled="_busy" OnClick="SaveAsync">Save</CraftButton>
                    <CraftButton Secondary Disabled="_busy" OnClick="Cancel">Cancel</CraftButton>
                </CraftCluster>
            </CraftStack>
        </CraftPanel>
    }
    else
    {
        <CraftCluster>
            @foreach (Collection table in Rules.Tables)
            {
                <CraftButton Secondary="@(table != _table)" Disabled="_busy" OnClick="() => Select(table)">@table.Name</CraftButton>
            }
        </CraftCluster>
        @foreach (Collection ledger in Rules.Tables.Where(item => item.Balance is not null))
        {
            <CraftPanel>
                <h2>On hand by @string.Join(" and ", ledger.Fields.Where(f => f.Required && !f.Many && f.Target is not null).Select(f => f.Name))</h2>
                @if (!Active(ledger.Name).Any())
                {
                    <p>No movements recorded.</p>
                }
                @foreach ((string location, long total) in Rules.Balances(ledger, _rows))
                {
                    <p>@Names(location) · @total</p>
                }
            </CraftPanel>
        }
        <CraftCluster>
            <h2>@_table.Name records</h2>
            @if (CanWrite && !_archived)
            {
                <CraftButton Disabled="_busy" OnClick="() => Edit(_table)">New @_table.Name</CraftButton>
            }
            <CraftButton Secondary Disabled="_busy" OnClick="RefreshAsync">Refresh</CraftButton>
            <label><input type="checkbox" @bind="_archived" /> Archived only</label>
        </CraftCluster>
        <input type="search" class="craft-input" aria-label="Search records" placeholder="Search records" @bind="_search" @bind:event="oninput" />
        @if (!Visible.Any())
        {
            <p>No matching records.</p>
        }
        @foreach (Entry row in Visible)
        {
            <CraftPanel @key="row.Id">
                <CraftStack>
                    <h3>@row.Label</h3>
                    @foreach (Column field in _table.Fields.Skip(1))
                    {
                        <span><strong>@field.Name</strong> @Display(row, field)</span>
                    }
                    <details>
                        <summary>Audit details</summary>
                        <p>Created @row.Created by @row.CreatedBy</p>
                        <p>Updated @row.Updated by @row.UpdatedBy · Revision @row.Revision</p>
                        @if (row.Deleted is not null)
                        {
                            <p>Archived @row.Deleted</p>
                        }
                    </details>
                    @if (row.Deleted is null)
                    {
                        @foreach (Collection child in Rules.Tables)
                        {
                            @foreach (Column link in child.Fields.Where(field => field.Target == row.Table))
                            {
                                <details>
                                    <summary>Related @child.Name · @link.Name</summary>
                                    @foreach (Entry item in Active(child.Name).Where(item => item.Links(link.Name).Contains(row.Id.ToString())))
                                    {
                                        <p>@item.Label</p>
                                        @if (CanWrite)
                                        {
                                            <CraftButton Secondary Disabled="_busy" OnClick="() => Edit(child, item)">Edit @item.Label</CraftButton>
                                        }
                                    }
                                    @if (CanWrite)
                                    {
                                        <CraftButton Secondary Disabled="_busy" OnClick="() => Edit(child, null, link, row)">Add @child.Name</CraftButton>
                                    }
                                </details>
                            }
                        }
                    }
                    @if (CanWrite)
                    {
                        <CraftCluster>
                            @if (row.Deleted is null)
                            {
                                <CraftButton Disabled="_busy" OnClick="() => Edit(_table, row)">Edit @row.Label</CraftButton>
                                <CraftButton Secondary Disabled="_busy" OnClick="() => ArchiveAsync(row)">Archive @row.Label</CraftButton>
                            }
                            else
                            {
                                <CraftButton Disabled="_busy" OnClick="() => RestoreAsync(row)">Restore @row.Label</CraftButton>
                            }
                        </CraftCluster>
                    }
                </CraftStack>
            </CraftPanel>
        }
    }
</CraftStack>

@code {
__Auth__    [CascadingParameter] public WorkspaceContext Context { get; set; } = default!;

    private Collection _table = Rules.Tables[0];
    private List<Entry> _rows = [];
    private Entry? _editing;
    private Dictionary<string, string> _original = [];
    private Dictionary<string, string>? _draft;
    private string? _error;
    private string _search = "";
    private bool _archived;
    private bool _busy;

    private bool IsDirty => _draft is not null && _draft.Any(pair => _original[pair.Key] != pair.Value);
    private bool CanWrite => Context.Data.Can("__Key__.write");
    private IEnumerable<Entry> Visible => _rows.Where(row => row.Table == _table.Name && (row.Deleted != null) == _archived
        && _table.Fields.Any(column => Display(row, column).Contains(_search, StringComparison.OrdinalIgnoreCase))).OrderBy(row => row.Label);

    private __Principal__

    protected override Task OnInitializedAsync() => RefreshAsync();

    private IEnumerable<Entry> Active(string table) => _rows.Where(row => row.Table == table && row.Deleted is null).OrderBy(row => row.Label);

    private string Names(string ids) => string.Join(" / ", ids.Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(id => _rows.FirstOrDefault(item => item.Id.ToString() == id)?.Label ?? "Unavailable"));

    private string Display(Entry row, Column field) => field.Target is null ? row.Value(field.Name) : Names(row.Value(field.Name));

    private string[] Selected(Column field) => _draft![field.Name].Split(',', StringSplitOptions.RemoveEmptyEntries);

    private void Toggle(Column field, string id, bool add)
        => _draft![field.Name] = string.Join(",", add ? Selected(field).Append(id) : Selected(field).Where(value => value != id));

    private void Select(Collection table)
    {
        _table = table;
        _archived = false;
        _search = "";
        Cancel();
    }

    private void Cancel()
    {
        _error = null;
        _draft = null;
        _original.Clear();
        _editing = null;
    }

    private void Edit(Collection table, Entry? row = null, Column? link = null, Entry? parent = null)
    {
        Select(table);
        _editing = row;
        _draft = table.Fields.ToDictionary(field => field.Name, field => row?.Value(field.Name) ?? "");
        if (link is not null)
            _draft[link.Name] = parent!.Id.ToString();

        _original = new(_draft);
    }

    private Task RefreshAsync() => RunAsync(null);
    private Task SaveAsync() => RunAsync(new("save", _table.Name, _editing?.Id ?? Guid.Empty, _editing?.Revision ?? 0, _draft));
    private Task ArchiveAsync(Entry row) => RunAsync(new("archive", row.Table, row.Id, row.Revision, null));
    private Task RestoreAsync(Entry row) => RunAsync(new("restore", row.Table, row.Id, row.Revision, null));

    private async Task RunAsync(Change? change)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            ClaimsPrincipal user = await UserAsync();
            if (change is not null)
                await Records.ApplyAsync(user, change, CancellationToken.None);

            Cancel();
            _rows = await Records.ReadAsync(user, CancellationToken.None);
        }
        catch (RuleError error)
        {
            _error = error.Message;
        }
        catch (UnauthorizedAccessException)
        {
            Cancel();
            _rows.Clear();
            _error = "Access denied.";
        }
        finally
        {
            _busy = false;
        }
    }
}
