using System.Security.Claims;

namespace CraftModules.__Entity__;

internal sealed class __Entity__Service
{
    private readonly List<Entry> _rows = [];

    internal Task<List<Entry>> ReadAsync(ClaimsPrincipal user, CancellationToken token)
        => Task.FromResult(new List<Entry>(_rows));

    internal Task<Entry> ApplyAsync(ClaimsPrincipal user, Change change, CancellationToken token)
    {
        Entry row = Rules.Apply(_rows, change, "Demo");
        _rows.RemoveAll(item => item.Id == row.Id);
        _rows.Add(row);
        return Task.FromResult(row);
    }
}
