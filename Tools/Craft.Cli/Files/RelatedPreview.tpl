using System.Security.Claims;

namespace CraftModules.__Entity__;

internal sealed class __Entity__Service : IChecks
{
    private readonly List<Activity> _history = [];

    internal Task<ActivityPage> HistoryAsync(ClaimsPrincipal user, int page, CancellationToken token)
        => Task.FromResult(new ActivityPage(_history.AsEnumerable().Reverse().Skip((page - 1) * 20).Take(20).ToArray(),
            _history.Count > page * 20));

    private readonly List<Entry> _rows = [];

    private IEnumerable<Entry> Active(string table) => _rows.Where(row => row.Table == table && row.Deleted is null);

    private Dictionary<string, string> Labels(IEnumerable<string> ids)
    {
        HashSet<string> keys = ids.ToHashSet();
        return _rows.Where(row => keys.Contains(row.Id.ToString())).ToDictionary(row => row.Id.ToString(), row => row.Label);
    }

    internal Task<ResultPage> ReadAsync(ClaimsPrincipal user, Browse query, CancellationToken token)
    {
        Collection table = query.Check();
        Column sort = table.Fields.Single(column => column.Name == (query.Sort ?? table.Fields[0].Name));
        IEnumerable<Entry> rows = _rows.Where(row => row.Table == query.Table && (row.Deleted != null) == query.Archived
            && (query.Id is null || row.Id == query.Id)
            && (query.Parent is null || row.Links(query.Link!).Contains(query.Parent.ToString()))
            && (query.Selected is null || query.Selected.Split(',').Contains(row.Id.ToString()))
            && (row.Values.Values.Any(value => value.Contains(query.Search, StringComparison.OrdinalIgnoreCase))
                || Labels(Rules.Links(row).Select(link => link.Target)).Values.Any(label => label.Contains(query.Search, StringComparison.OrdinalIgnoreCase))));
        object Key(Entry row) => sort.Numeric ? int.TryParse(row.Value(sort.Name), out int number) ? number : 0
            : row.Value(sort.Name).ToUpperInvariant();
        IOrderedEnumerable<Entry> ordered = query.Descending ? rows.OrderByDescending(Key) : rows.OrderBy(Key);
        Entry[] page = ordered.ThenBy(row => row.Id).Skip(query.Offset).Take(query.Size + 1).ToArray();
        Entry[] items = page.Take(query.Size).ToArray();
        return Task.FromResult(new ResultPage(items, page.Length > query.Size,
            Labels(items.SelectMany(Rules.Links).Select(link => link.Target))));
    }

    internal Task<StockPage> StockAsync(ClaimsPrincipal user, Browse query, CancellationToken token)
    {
        Collection table = query.Check();
        Balance[] page = Active(table.Name).GroupBy(row => Rules.Location(table, row))
            .OrderBy(group => group.Key).Skip(query.Offset).Take(query.Size + 1)
            .Select(group => new Balance(group.Key, group.Sum(row => Rules.Amount(table, row)))).ToArray();
        return Task.FromResult(new StockPage(page.Take(query.Size).ToArray(), page.Length > query.Size,
            Labels(page.SelectMany(item => item.Location.Split(',')))));
    }

    public bool Referenced(string id)
        => _rows.Any(row => row.Deleted is null && Rules.Links(row).Any(link => link.Target == id));

    public bool ValidTargets(string table, string[] ids)
        => Active(table).Count(row => ids.Contains(row.Id.ToString())) == ids.Length;

    public bool Duplicate(string table, string field, string value, string except)
        => Active(table).Any(row => row.Id.ToString() != except && value.Equals(row.Value(field), StringComparison.OrdinalIgnoreCase));

    public bool Negative(Collection table, Entry? previous, Entry next)
        => Active(table.Name).Where(row => row.Id != next.Id).Append(next).Where(row => row.Deleted is null)
            .GroupBy(row => Rules.Location(table, row)).Any(group => group.Sum(row => Rules.Amount(table, row)) < 0);

    internal Task<Entry> ApplyAsync(ClaimsPrincipal user, Change change, CancellationToken token)
    {
        Entry row = Rules.Apply(this, _rows.SingleOrDefault(item => item.Id == change.Id), change, "Demo");
        _history.Add(Activity.Capture(_rows.SingleOrDefault(item => item.Id == row.Id), row, change.Action));
        _rows.RemoveAll(item => item.Id == row.Id);
        _rows.Add(row);
        return Task.FromResult(row);
    }

    internal bool Sharing => false;
    internal Task<GrantPage> GrantsAsync(ClaimsPrincipal user, Guid warehouse, int page, CancellationToken token) => throw new NotSupportedException();
    internal Task<Recipient[]> SearchAsync(ClaimsPrincipal user, string search, CancellationToken token) => throw new NotSupportedException();
    internal Task GrantAsync(ClaimsPrincipal user, Grant grant, CancellationToken token) => throw new NotSupportedException();
}
