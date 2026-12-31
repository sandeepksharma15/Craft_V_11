@namespace CraftModules.__Entity__
@using Craft.Blazor.Application
@using Craft.Blazor.CSS
@using System.Security.Claims
@using Microsoft.AspNetCore.Components
@using Microsoft.AspNetCore.Components.Web
@inject __Entity__Service Records

<CraftStack>
    @if (_notice is not null)
    {
        <p role="status">@_notice</p>
    }
    @if (_error is not null)
    {
        <p role="alert">@(_invalid is null ? _error : $"Check {_invalid} before saving.")</p>
    }
    @if (_draft is not null)
    {
        <WorkspaceEditGuard Dirty="@IsDirty" />
        <CraftPanel>
            <CraftStack>
                <h2>@(_editing is null ? "New" : "Edit") @_table.Name</h2>
                @if (_latest is not null)
                {
                    <h3>Current revision @_latest.Revision</h3>
                    @foreach (Column column in _table.Fields.Where(column => _latest.Value(column.Name) != _original[column.Name]))
                    {
                        <p>@column.Name changed to @(ConflictValue(column, true)). Your draft contains @(ConflictValue(column, false)).</p>
                    }
                    <CraftCluster>
                        <CraftButton Secondary OnClick="() => ResolveAsync(false)">Load current values</CraftButton>
                        <CraftButton OnClick="() => ResolveAsync(true)">Review my changes on latest</CraftButton>
                    </CraftCluster>
                }
                @foreach (Column field in _table.Fields)
                {
                    bool invalid = field.Name == _invalid;
                    string title = field.Name + (field.Required ? "" : " (optional)");
                    @if (field.Target is not null)
                    {
                        Choices options = _choices[field.Name];
                        <CraftCluster>
                            <input type="search" class="craft-input" aria-label="@($"Search {field.Name} choices")"
                                   maxlength="200" @bind="options.Search" @bind:event="oninput" />
                            <CraftButton Secondary Disabled="_busy" OnClick="() => FindAsync(field, 1)">Find @field.Name</CraftButton>
                            @if (options.More || options.Page > 1)
                            {
                                <CraftButton Secondary Disabled="@(_busy || options.Page == 1)" OnClick="() => FindAsync(field, options.Page - 1)">Previous @field.Name choices</CraftButton>
                                <CraftButton Secondary Disabled="@(_busy || !options.More)" OnClick="() => FindAsync(field, options.Page + 1)">Next @field.Name choices</CraftButton>
                            }
                        </CraftCluster>
                    }
                    @if (field.Target is not null && _choices[field.Name].Unavailable.Length > 0)
                    {
                        <span role="alert">@field.Name contains unavailable selections. Remove or replace them before saving.</span>
                        <CraftButton Secondary OnClick="() => RemoveUnavailable(field)">Remove unavailable @field.Name</CraftButton>
                    }
                    @if (field.Many)
                    {
                        <fieldset tabindex="-1" @ref="_controls[field.Name]" aria-invalid="@(invalid ? "true" : null)"
                                   aria-describedby="@(invalid ? _errorId : null)">
                            <legend>@title</legend>
                            @foreach (Entry choice in _choices[field.Name].Items)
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
                            <select @ref="_controls[field.Name]" aria-invalid="@(invalid ? "true" : null)"
                                   aria-describedby="@(invalid ? _errorId : null)" @key="_choices[field.Name].Items" class="craft-input" required="@field.Required" @bind="_draft[field.Name]">
                                <option value="">Select @field.Target</option>
                                @foreach (Entry choice in _choices[field.Name].Items)
                                {
                                    <option value="@choice.Id">@choice.Label</option>
                                }
                            </select>
                        </label>
                    }
                    else
                    {
                        <label>@title
                            <input @ref="_controls[field.Name]" aria-invalid="@(invalid ? "true" : null)"
                                   aria-describedby="@(invalid ? _errorId : null)" class="craft-input" type="@(field.Numeric ? "number" : "text")" required="@field.Required"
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
                    @if (invalid)
                    {
                        <span id="@_errorId" class="craft-error">@_error</span>
                    }
                    @if (field.Target is not null && !_choices[field.Name].Items.Any())
                    {
                        <span>No choices found. Clear the search or add a @field.Target first.</span>
                    }
                }
                <CraftCluster>
                    <CraftButton Disabled="@(_busy || _latest is not null)" OnClick="SaveAsync">Save</CraftButton>
                    <CraftButton Secondary Disabled="_busy" OnClick="RefreshAfterCancelAsync">Cancel</CraftButton>
                </CraftCluster>
            </CraftStack>
        </CraftPanel>
    }
    else
    {
        @if (_owner is null)
        {
            <CraftButton Secondary Disabled="_busy" OnClick="() => HistoryAsync(1)">Activity history</CraftButton>
            @if (_history is not null)
            {
                <CraftPanel>
                    <h2>Recent activity · Page @_historyPage</h2>
                    @if (_history.Items.Length == 0)
                    {
                        <p>No recorded changes yet.</p>
                    }
                    @foreach (Activity item in _history.Items)
                    {
                        <p>@item.Time.ToString("u") · @item.Actor · @item.Action @item.Table @item.Record
                            @if (item.Revision.HasValue)
                            {
                                <span> · Revision @item.Revision</span>
                            }
                            @if (item.Member is not null)
                            {
                                <span> · Member @item.Member</span>
                            }
                            @if (item.Before is not null || item.After is not null)
                            {
                                <span> · @(item.Before ?? "None") → @(item.After ?? "None")</span>
                            }
                        </p>
                    }
                    <CraftButton Secondary Disabled="@(_busy || _historyPage == 1)" OnClick="() => HistoryAsync(_historyPage - 1)">Previous activity</CraftButton>
                    <CraftButton Secondary Disabled="@(_busy || !_history.More)" OnClick="() => HistoryAsync(_historyPage + 1)">Next activity</CraftButton>
                    <CraftButton Secondary OnClick="() => { _history = null; }">Close activity</CraftButton>
                </CraftPanel>
            }
        }
        @if (Records.Sharing)
        {
            <details>
                <summary>@(_owner is null ? "Warehouse access" : "Shared inventory")</summary>
                <p>Your account ID is @_actor. Enter the granting owner's account ID to open shared inventory.</p>
                <CraftCluster>
                    <label>Owner ID <input class="craft-input" @bind="_requestedOwner" /></label>
                    <CraftButton Secondary Disabled="_busy" OnClick="OpenSharedAsync">Open shared inventory</CraftButton>
                    <CraftButton Secondary Disabled="_busy" OnClick="OpenPrivateAsync">My inventory</CraftButton>
                </CraftCluster>
                @if (_owner is not null)
                {
                    <p>Viewing @_owner. Posting requires adjustment permission at the selected warehouse.</p>
                }
            </details>
        }
        <CraftCluster>
            @foreach (Collection table in Rules.Tables.Where(Available))
            {
                <CraftButton Secondary="@(table != _table)" Disabled="_busy" OnClick="() => SelectAsync(table)">@table.Name</CraftButton>
            }
        </CraftCluster>
        @foreach (var pair in _stock)
        {
            Collection ledger = Rules.Table(pair.Key);
            StockPage stock = pair.Value;
            <CraftPanel>
                <h2>On hand by @string.Join(" and ", Rules.Keys(ledger).Select(column => column.Name))</h2>
                @if (stock.Items.Length == 0)
                {
                    <p>No movements recorded on this page.</p>
                }
                @foreach (Balance item in stock.Items)
                {
                    <p>@Names(item.Location, stock.Labels) · @item.Total</p>
                }
                @if (stock.More || _stockPage[ledger.Name] > 1)
                {
                    <CraftCluster>
                        <CraftButton Secondary Disabled="@(_busy || _stockPage[ledger.Name] == 1)" OnClick="() => StockAsync(ledger, -1)">Previous balances</CraftButton>
                        <CraftButton Secondary Disabled="@(_busy || !stock.More)" OnClick="() => StockAsync(ledger, 1)">Next balances</CraftButton>
                    </CraftCluster>
                }
            </CraftPanel>
        }
        <CraftCluster>
            <h2>@_table.Name records</h2>
            @if (CanAdd(_table) && !_archived)
            {
                <CraftButton Disabled="_busy" OnClick="() => EditAsync(_table)">New @_table.Name</CraftButton>
            }
__Examples__            <CraftButton Secondary Disabled="_busy" OnClick="RefreshAsync">Refresh</CraftButton>
            <label><input type="checkbox" disabled="@_busy" @bind="_archived" @bind:after="FilterAsync" /> Archived only</label>
        </CraftCluster>
        <CraftCluster>
            <input type="search" class="craft-input" aria-label="Search records" maxlength="200" placeholder="Search records" @bind="_search" @bind:event="oninput" />
            <label>Sort records
                <select class="craft-input" @bind="_sort">
                    @foreach (Column option in _table.Fields.Where(column => column.Target is null))
                    {
                        <option value="@option.Name">@option.Name</option>
                    }
                </select>
            </label>
            <label><input type="checkbox" @bind="_descending" /> Descending</label>
            <CraftButton Secondary Disabled="_busy" OnClick="FilterAsync">Apply filters</CraftButton>
            @if (_parent is not null)
            {
                <CraftButton Secondary Disabled="_busy" OnClick="() => SelectAsync(_table)">Clear @_link filter</CraftButton>
            }
        </CraftCluster>
        <CraftCluster>
            <CraftButton Secondary Disabled="@(_busy || _page == 1)" OnClick="() => MoveAsync(-1)">Previous records</CraftButton>
            <span role="status">Page @_page · @_result.Items.Length records</span>
            <CraftButton Secondary Disabled="@(_busy || !_result.More)" OnClick="() => MoveAsync(1)">Next records</CraftButton>
        </CraftCluster>
        @if (_result.Items.Length == 0)
        {
            <p>No matching records.</p>
        }
        @foreach (Entry row in _result.Items)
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
                        @foreach (Collection child in Rules.Tables.Where(Available))
                        {
                            @foreach (Column link in child.Fields.Where(field => field.Target == row.Table))
                            {
                                <details>
                                    <summary>Related @child.Name · @link.Name</summary>
                                    <CraftButton Secondary Disabled="_busy" OnClick="() => SelectAsync(child, link, row)">Browse @child.Name</CraftButton>
                                    @if (CanAdd(child))
                                    {
                                        <CraftButton Secondary Disabled="_busy" OnClick="() => EditAsync(child, null, link, row)">Add @child.Name</CraftButton>
                                    }
                                </details>
                            }
                        }
                    }
                    @if (Records.Sharing && CanWrite && row.Table == "Warehouse" && row.Deleted is null)
                    {
                        <details>
                            <summary>Share @row.Label</summary>
                            <p>Access includes the product catalogue and movements at this warehouse. Adjust allows posting new movements.</p>
                            @{ AccessForm form = AccessFor(row.Id); }
                            @if (Context.Data.Can("accounts.read"))
                            {
                                <label>Find account by email <input class="craft-input" @bind="form.Search" /></label>
                                <CraftButton Secondary Disabled="_busy" OnClick="() => SearchAccountsAsync(form)">Find accounts</CraftButton>
                                @foreach (Recipient account in form.Matches)
                                {
                                    <CraftButton Secondary OnClick="() => form.Member = account.Id">Select @account.Email</CraftButton>
                                }
                            }
                            <label>Member account ID <input class="craft-input" @bind="form.Member" /></label>
                            <label>Permission
                                <select class="craft-input" @bind="form.Permission">
                                    <option value="read">Read</option>
                                    <option value="adjust">Adjust</option>
                                    <option value="revoke">Revoke</option>
                                </select>
                            </label>
                            <CraftButton Disabled="_busy" OnClick="() => ShareAsync(row)">Update access to @row.Label</CraftButton>
                            <CraftButton Secondary Disabled="_busy" OnClick="() => GrantsAsync(row, 1)">Review access</CraftButton>
                            @if (form.Page > 0)
                            {
                                <p role="status">Page @form.Page · @form.Items.Length grants</p>
                                @foreach (Grant grant in form.Items)
                                {
                                    <CraftCluster>
                                        <span>@grant.Member · @grant.Permission</span>
                                        <CraftButton Secondary Disabled="_busy" OnClick="() => Pick(form, grant)">Change @grant.Member</CraftButton>
                                        <CraftButton Secondary Disabled="_busy" OnClick="() => Pick(form, grant, true)">Revoke @grant.Member</CraftButton>
                                    </CraftCluster>
                                }
                                <CraftButton Secondary Disabled="@(_busy || form.Page == 1)" OnClick="() => GrantsAsync(row, form.Page - 1)">Previous grants</CraftButton>
                                <CraftButton Secondary Disabled="@(_busy || !form.More)" OnClick="() => GrantsAsync(row, form.Page + 1)">Next grants</CraftButton>
                            }
                        </details>
                    }
                    @if (CanWrite)
                    {
                        <CraftCluster>
                            @if (row.Deleted is null)
                            {
                                <CraftButton Disabled="_busy" OnClick="() => EditAsync(_table, row)">Edit @row.Label</CraftButton>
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

    private sealed class Choices
    {
        public string Search { get; set; } = "";
        public int Page { get; set; } = 1;
        public bool More { get; set; }
        public string[] Unavailable { get; set; } = [];
        public Entry[] Items { get; set; } = [];
    }

    private readonly Dictionary<string, Choices> _choices = [];
    private readonly Dictionary<string, StockPage> _stock = [];
    private readonly Dictionary<string, int> _stockPage = [];
    private Collection _table = Rules.Tables[0];
    private ResultPage _result = new([], false, []);
    private Entry? _editing;
    private Entry? _latest;
    private Dictionary<string, string> _latestLabels = [];

    private string ConflictValue(Column column, bool current)
    {
        string value = current ? _latest!.Value(column.Name) : _draft![column.Name];
        if (column.Target is null || value.Length == 0)
            return value;

        return Names(value, current ? _latestLabels : _choices[column.Name].Items
            .ToDictionary(item => item.Id.ToString(), item => item.Label));
    }
    private Dictionary<string, string> _original = [];
    private Dictionary<string, string>? _draft;
    private readonly Dictionary<string, ElementReference> _controls = [];
    private readonly string _errorId = $"detail-{Guid.NewGuid():N}";
    private string? _invalid;
    private bool _focusInvalid;
    private string? _error;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusInvalid && _invalid is not null && _controls.TryGetValue(_invalid, out ElementReference control))
        {
            _focusInvalid = false;
            await control.FocusAsync();
        }
    }

    private string? _notice;
    private string? _actor;
    private string? _owner;
    private ActivityPage? _history;
    private int _historyPage;

    private Task HistoryAsync(int page) => RunAsync(async user =>
    {
        _history = await Records.HistoryAsync(user, page, CancellationToken.None);
        _historyPage = page;
    });

    private string? _link;
    private Guid? _parent;
    private string _requestedOwner = "";
    private readonly Dictionary<Guid, AccessForm> _accessForms = [];
    private string _search = "";
    private string _sort = Rules.Tables[0].Fields[0].Name;
    private int _page = 1;
    private bool _descending;
    private bool _archived;
    private bool _busy;

    private bool IsDirty => _draft is not null && _draft.Any(pair => _original[pair.Key] != pair.Value);
    private bool CanWrite => Context.Data.Can("__Key__.write") && _owner is null;
    private bool CanAdd(Collection table) => CanWrite || _result.CanPost && Context.Data.Can("__Key__.write") && table.Name == "StockTransaction";
    private bool Available(Collection table) => _owner is null || table.Name is "Product" or "Warehouse" or "StockTransaction";

    private __Principal__

    protected override Task OnInitializedAsync() => RefreshAsync();

    private static string Names(string ids, Dictionary<string, string> labels)
        => string.Join(" / ", ids.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(id => labels.GetValueOrDefault(id, "Unavailable")));

    private string Display(Entry row, Column field) => field.Target is null ? row.Value(field.Name) : Names(row.Value(field.Name), _result.Labels);

    private string[] Selected(Column field) => _draft![field.Name].Split(',', StringSplitOptions.RemoveEmptyEntries);

    private void RemoveUnavailable(Column field)
    {
        Choices choices = _choices[field.Name];
        _draft![field.Name] = string.Join(",", Selected(field).Except(choices.Unavailable));
        choices.Unavailable = [];
    }

    private void Toggle(Column field, string id, bool add)
        => _draft![field.Name] = string.Join(",", add ? Selected(field).Append(id) : Selected(field).Where(value => value != id));

    private void Select(Collection table)
    {
        _table = table;
        _search = "";
        _sort = table.Fields[0].Name;
        _page = 1;
        _archived = false;
        _descending = false;
        _parent = null;
        _link = null;
        _result = new([], false, []);
        Cancel();
    }

    private Task SelectAsync(Collection table, Column? link = null, Entry? parent = null)
    {
        Select(table);
        _link = link?.Name;
        _parent = parent?.Id;
        return RefreshAsync();
    }

    private Task OpenSharedAsync()
    {
        if (string.IsNullOrWhiteSpace(_requestedOwner))
        {
            _error = "Enter the owner's account ID.";
            return Task.CompletedTask;
        }

        _owner = _requestedOwner.Trim();
        _stock.Clear();
        _stockPage.Clear();
        return SelectAsync(Rules.Table("StockTransaction"));
    }

    private Task OpenPrivateAsync()
    {
        _owner = null;
        _stock.Clear();
        _stockPage.Clear();
        return SelectAsync(Rules.Tables[0]);
    }

    private sealed class AccessForm
    {
        internal int Page;
        internal bool More;
        internal Grant[] Items = [];
        internal Recipient[] Matches = [];
        internal string Search { get; set; } = "";
        internal string Member { get; set; } = "";
        internal string Permission { get; set; } = "read";
    }

    private AccessForm AccessFor(Guid id)
    {
        if (!_accessForms.TryGetValue(id, out AccessForm? form))
        {
            form = new();
            _accessForms.Add(id, form);
        }

        return form;
    }

    private void Pick(AccessForm form, Grant grant, bool revoke = false)
    {
        form.Member = grant.Member;
        form.Permission = revoke ? "revoke" : grant.Permission;
        _notice = "Confirm the permission with Update access.";
    }

    private Task SearchAccountsAsync(AccessForm form) => RunAsync(async user =>
        form.Matches = await Records.SearchAsync(user, form.Search, CancellationToken.None));

    private Task GrantsAsync(Entry row, int page)
        => RunAsync(user => LoadGrantsAsync(user, row, page));

    private async Task LoadGrantsAsync(ClaimsPrincipal user, Entry row, int page)
    {
        AccessForm form = AccessFor(row.Id);
        GrantPage result = await Records.GrantsAsync(user, row.Id, page, CancellationToken.None);
        form.Items = result.Items;
        form.More = result.More;
        form.Page = page;
    }

    private Task ShareAsync(Entry row) => RunAsync(async user =>
    {
        AccessForm form = AccessFor(row.Id);
        await Records.GrantAsync(user, new(row.Id, form.Member.Trim(), form.Permission), CancellationToken.None);
        _notice = $"Updated access to {row.Label}.";
        _accessForms.Remove(row.Id);
        await LoadGrantsAsync(user, row, 1);
    });

    private void Cancel()
    {
        _invalid = null;
        _controls.Clear();
        _error = null;
        _draft = null;
        _original.Clear();
        _choices.Clear();
        _latest = _editing = null;
    }

    private Task EditAsync(Collection table, Entry? row = null, Column? link = null, Entry? parent = null,
        Dictionary<string, string>? changes = null)
        => RunAsync(async user =>
        {
            if (table != _table)
                Select(table);

            _editing = row;
            _draft = table.Fields.ToDictionary(field => field.Name, field => row?.Value(field.Name) ?? "");
            if (link is not null)
                _draft[link.Name] = parent!.Id.ToString();

            _original = new(_draft);
            if (changes is not null)
            {
                foreach ((string key, string value) in changes)
                    _draft[key] = value;
            }

            foreach (Column field in table.Fields.Where(column => column.Target is not null))
                _choices[field.Name] = new();

            foreach (Column field in table.Fields.Where(column => column.Target is not null))
                await LoadChoicesAsync(user, field, 1);
        });

    private Task FindAsync(Column field, int page) => RunAsync(user => LoadChoicesAsync(user, field, page));

    private async Task LoadChoicesAsync(ClaimsPrincipal user, Column field, int page)
    {
        Choices choices = _choices[field.Name];
        ResultPage result = await Records.ReadAsync(user, new(field.Target!, page, 20, choices.Search, Owner: _owner, Posting: true), CancellationToken.None);
        string[] ids = Selected(field).Except(result.Items.Select(item => item.Id.ToString())).ToArray();
        Entry[] pinned = ids.Length == 0 ? [] : (await Records.ReadAsync(user,
            new(field.Target!, Size: 100, Owner: _owner, Selected: string.Join(",", ids), Posting: true), CancellationToken.None)).Items;
        choices.Items = [.. pinned, .. result.Items];
        choices.Unavailable = ids.Except(pinned.Select(item => item.Id.ToString())).ToArray();
        choices.More = result.More;
        choices.Page = page;
    }

    private Task FilterAsync()
    {
        _page = 1;
        return RefreshAsync();
    }

    private Task MoveAsync(int delta) => RunAsync(async user =>
    {
        int page = _page + delta;
        _result = await PageAsync(user, page);
        _page = page;
    });

    private Task StockAsync(Collection ledger, int delta) => RunAsync(async user =>
    {
        int page = _stockPage[ledger.Name] + delta;
        _stock[ledger.Name] = await Records.StockAsync(user, new(ledger.Name, page, 10, Owner: _owner), CancellationToken.None);
        _stockPage[ledger.Name] = page;
    });

__ExampleAction__    private Task RefreshAfterCancelAsync()
    {
        Cancel();
        return RefreshAsync();
    }

    private Task RefreshAsync() => RunAsync(LoadAsync);

    private Task<ResultPage> PageAsync(ClaimsPrincipal user, int page)
        => Records.ReadAsync(user, new(_table.Name, page, 20, _search, _sort, _descending, _archived,
            _link, _parent, Owner: _owner), CancellationToken.None);

    private async Task LoadAsync(ClaimsPrincipal user)
    {
        _history = null;
        _accessForms.Clear();
        _actor = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        _result = await PageAsync(user, _page);
        foreach (Collection ledger in Rules.Tables.Where(item => item.Balance is not null && Available(item)))
        {
            int page = _stockPage.GetValueOrDefault(ledger.Name, 1);
            _stockPage[ledger.Name] = page;
            _stock[ledger.Name] = await Records.StockAsync(user, new(ledger.Name, page, 10, Owner: _owner), CancellationToken.None);
        }
    }

    private Task SaveAsync() => ChangeAsync(new("save", _table.Name, _editing?.Id ?? Guid.Empty, _editing?.Revision ?? 0, _draft, _owner));
    private Task ArchiveAsync(Entry row) => ChangeAsync(new("archive", row.Table, row.Id, row.Revision, null));
    private Task RestoreAsync(Entry row) => ChangeAsync(new("restore", row.Table, row.Id, row.Revision, null));

    private Task ChangeAsync(Change change) => RunAsync(async user =>
    {
        try
        {
            await Records.ApplyAsync(user, change, CancellationToken.None);
        }
        catch (RuleError conflict) when (conflict.Conflict)
        {
            if (_editing is not null)
            {
                ResultPage latest = await Records.ReadAsync(user, new(change.Table, Id: change.Id, Owner: _owner), CancellationToken.None);
                _latest = latest.Items.SingleOrDefault();
                _latestLabels = latest.Labels;
            }
            else
                await LoadAsync(user);

            _error = _latest is null ? "Record unavailable or changed. Review current records before retrying." : conflict.Message;
            return;
        }

        Cancel();
        await LoadAsync(user);
    });

    private async Task ResolveAsync(bool keep)
    {
        Dictionary<string, string> changes = _draft!.Where(pair => keep && pair.Value != _original[pair.Key]).ToDictionary();
        Entry latest = _latest!;
        Cancel();
        await EditAsync(_table, latest, changes: changes);
    }

    private async Task RunAsync(Func<ClaimsPrincipal, Task> action)
    {
        if (_busy)
            return;

        _busy = true;
        _invalid = null;
        _focusInvalid = false;
        _error = _notice = null;
        try
        {
            await action(await UserAsync());
        }
        catch (RuleError error)
        {
            _error = error.Message;
            _invalid = _draft is null ? null : error.Field;
            _focusInvalid = _invalid is not null;
        }
        catch (UnauthorizedAccessException)
        {
            Cancel();
            _history = null;
            _stock.Clear();
            _result = new([], false, []);
            _error = "Access denied.";
        }
        finally
        {
            _busy = false;
        }
    }
}
