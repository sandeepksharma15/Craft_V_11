using System.Globalization;
using System.Text.Json;

namespace CraftModules.Inventory;

internal sealed record Column(string Name, string? Target, bool Many, bool Required, bool Unique,
    int Length, int? Minimum, int? Maximum)
{
    public bool Numeric => Minimum.HasValue || Maximum.HasValue;
}

internal sealed record Collection(string Name, Column[] Fields, string? Balance);
internal sealed record Change(string Action, string Table, Guid Id, long Revision, Dictionary<string, string>? Values, string? Owner = null);
internal sealed record ActivityPage(Activity[] Items, bool More);
internal sealed record Activity(DateTimeOffset Time, string Actor, string Action, string Table, Guid Record,
    long? Revision, string? Member, string? Before, string? After)
{
    internal static Activity Capture(Entry? prior, Entry row, string action)
    {
        string? balance = Rules.Table(row.Table).Balance;
        return new(row.Updated, row.UpdatedBy, prior is null ? "create" : action, row.Table, row.Id, row.Revision, null,
            balance is null || prior?.Deleted is not null ? null : prior?.Value(balance),
            balance is null || row.Deleted is not null ? null : row.Value(balance));
    }
}

internal sealed record GrantPage(Grant[] Items, bool More);
internal sealed record Recipient(string Id, string Email);
internal sealed record Grant(Guid Warehouse, string Member, string Permission);
internal sealed record Balance(string Location, long Total);
internal sealed record ResultPage(Entry[] Items, bool More, Dictionary<string, string> Labels, bool CanPost = false);
internal sealed record StockPage(Balance[] Items, bool More, Dictionary<string, string> Labels);
internal sealed record Browse(string Table, int Page = 1, int Size = 20, string Search = "", string? Sort = null,
    bool Descending = false, bool Archived = false, string? Link = null, Guid? Parent = null,
    Guid? Id = null, string? Owner = null, string? Selected = null, bool Posting = false)
{
    internal int Offset => (Page - 1) * Size;

    internal Collection Check()
    {
        Collection table = Rules.Table(Table);
        if (Page is < 1 or > 1000000 || Size is < 1 or > 100 || Search is null || Search.Length > 200
            || Sort is not null && !table.Fields.Any(column => column.Name == Sort && column.Target is null)
            || (Link is null) != (Parent is null)
            || Link is not null && !table.Fields.Any(column => column.Name == Link && column.Target is not null)
            || Selected is not null && (Selected.Length > 3699 || Selected.Split(',').Any(id => !Guid.TryParseExact(id, "D", out _))))
            throw new RuleError("Invalid page, filter or sort.", code: "query");

        return table;
    }
}

internal interface IChecks
{
    bool Referenced(string id);
    bool ValidTargets(string table, string[] ids);
    bool Duplicate(string table, string field, string value, string except);
    bool Negative(Collection table, Entry? previous, Entry next);
}

internal sealed record Entry(Guid Id, string Table, long Revision, Dictionary<string, string> Values,
    DateTimeOffset Created, string CreatedBy, DateTimeOffset Updated, string UpdatedBy, DateTimeOffset? Deleted)
{
    public int SchemaVersion => 2;
    public string Value(string name) => Values.GetValueOrDefault(name, "");
    public string Label => Value(Rules.Tables.Single(table => table.Name == Table).Fields[0].Name);
    public string[] Links(string field) => Value(field).Split(',', StringSplitOptions.RemoveEmptyEntries);
}

internal sealed class RuleError(string message, bool conflict = false, string code = "invalid", string? fieldName = null) : Exception(message)
{
    public bool Conflict => conflict;
    public string Code => conflict ? "module.conflict" : "module." + code;
    public string? Field => fieldName;
}

internal static class Rules
{
    internal static readonly Collection[] Tables = JsonSerializer.Deserialize<Collection[]>("[{\u0022Name\u0022:\u0022Category\u0022,\u0022Fields\u0022:[{\u0022Name\u0022:\u0022Name\u0022,\u0022Target\u0022:null,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:true,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null}],\u0022Balance\u0022:null},{\u0022Name\u0022:\u0022Supplier\u0022,\u0022Fields\u0022:[{\u0022Name\u0022:\u0022Name\u0022,\u0022Target\u0022:null,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:true,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null},{\u0022Name\u0022:\u0022Contact\u0022,\u0022Target\u0022:null,\u0022Many\u0022:false,\u0022Required\u0022:false,\u0022Unique\u0022:false,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null}],\u0022Balance\u0022:null},{\u0022Name\u0022:\u0022Warehouse\u0022,\u0022Fields\u0022:[{\u0022Name\u0022:\u0022Name\u0022,\u0022Target\u0022:null,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:true,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null}],\u0022Balance\u0022:null},{\u0022Name\u0022:\u0022Product\u0022,\u0022Fields\u0022:[{\u0022Name\u0022:\u0022Sku\u0022,\u0022Target\u0022:null,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:true,\u0022Length\u0022:32,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null},{\u0022Name\u0022:\u0022Name\u0022,\u0022Target\u0022:null,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:false,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null},{\u0022Name\u0022:\u0022Category\u0022,\u0022Target\u0022:\u0022Category\u0022,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:false,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null},{\u0022Name\u0022:\u0022Suppliers\u0022,\u0022Target\u0022:\u0022Supplier\u0022,\u0022Many\u0022:true,\u0022Required\u0022:true,\u0022Unique\u0022:false,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null}],\u0022Balance\u0022:null},{\u0022Name\u0022:\u0022StockTransaction\u0022,\u0022Fields\u0022:[{\u0022Name\u0022:\u0022Reference\u0022,\u0022Target\u0022:null,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:true,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null},{\u0022Name\u0022:\u0022Product\u0022,\u0022Target\u0022:\u0022Product\u0022,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:false,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null},{\u0022Name\u0022:\u0022Warehouse\u0022,\u0022Target\u0022:\u0022Warehouse\u0022,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:false,\u0022Length\u0022:100,\u0022Minimum\u0022:null,\u0022Maximum\u0022:null},{\u0022Name\u0022:\u0022Quantity\u0022,\u0022Target\u0022:null,\u0022Many\u0022:false,\u0022Required\u0022:true,\u0022Unique\u0022:false,\u0022Length\u0022:100,\u0022Minimum\u0022:-1000000,\u0022Maximum\u0022:1000000}],\u0022Balance\u0022:\u0022Quantity\u0022}]")!;

    internal static IEnumerable<(string Field, string Target)> Links(Entry row)
        => Tables.Single(table => table.Name == row.Table).Fields.Where(field => field.Target is not null)
            .SelectMany(field => row.Links(field.Name).Select(id => (field.Name, id)));

    internal static Collection Table(string name) => Tables.SingleOrDefault(item => item.Name == name)
        ?? throw new RuleError("Unknown collection.", code: "query");

    internal static Column[] Keys(Collection table)
        => table.Fields.Where(field => field.Target is not null && field.Required && !field.Many).ToArray();

    internal static string Location(Collection table, Entry row)
        => string.Join(",", Keys(table).Select(key => row.Value(key.Name)));

    internal static long Amount(Collection table, Entry row)
        => long.Parse(row.Value(table.Balance!), CultureInfo.InvariantCulture);

    internal static Entry Apply(IChecks checks, Entry? prior, Change change, string actor)
    {
        Collection table = Table(change.Table);
        if (change.Id == Guid.Empty ? change.Revision != 0 : prior is null || prior.Table != change.Table || prior.Revision != change.Revision)
            throw new RuleError("Record unavailable or changed. Refresh and try again.", true);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        Entry row = prior ?? new Entry(Guid.NewGuid(), table.Name, 0, [], now, actor, now, actor, null);
        row = row with { Revision = row.Revision + 1, Updated = now, UpdatedBy = actor };
        switch (change.Action)
        {
            case "archive" when prior is { Deleted: null }:
                if (checks.Referenced(row.Id.ToString()))
                    throw new RuleError("Archive or reassign the related records first.", code: "referenced");
                row = row with { Deleted = now };
                break;
            case "restore" when prior?.Deleted is not null:
                row = row with { Deleted = null, Values = new(row.Values) };
                break;
            case "save" when row.Deleted is null && change.Values is not null:
                row = row with { Values = new(change.Values) };
                break;
            default:
                throw new RuleError("Invalid action for this record.");
        }

        if (row.Deleted is null)
            Validate(checks, table, row);

        if (table.Balance is not null && checks.Negative(table, prior, row))
            throw new RuleError("This change would make the balance negative.", code: "balance", fieldName: table.Balance);

        return row;
    }

    private static void Validate(IChecks checks, Collection table, Entry row)
    {
        if (row.Values.Keys.Except(table.Fields.Select(field => field.Name)).Any())
            throw new RuleError("Unknown field.");

        foreach (Column field in table.Fields)
        {
            string value = row.Value(field.Name)?.Trim() ?? "";
            if (value == "" && field.Required)
                throw new RuleError($"{field.Name} is required.", code: "required", fieldName: field.Name);

            if (value != "" && field.Target is not null)
            {
                string[] ids = value.Split(',');
                if (ids.Length > (field.Many ? 100 : 1) || ids.Distinct().Count() != ids.Length
                    || ids.Any(id => !Guid.TryParseExact(id, "D", out _)) || !checks.ValidTargets(field.Target, ids))
                    throw new RuleError($"Select valid, distinct records for {field.Name}.", code: "lookup", fieldName: field.Name);
            }
            else if (value != "" && field.Numeric)
            {
                if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number)
                    || number < field.Minimum || number > field.Maximum || number == 0 && field.Name == table.Balance)
                    throw new RuleError($"Enter a valid whole number for {field.Name} within the displayed limits.", code: "range", fieldName: field.Name);

                value = number.ToString(CultureInfo.InvariantCulture);
            }
            else if (value.Length > field.Length)
                throw new RuleError($"{field.Name} allows at most {field.Length} characters.", code: "length", fieldName: field.Name);

            if (field.Unique && value != "" && checks.Duplicate(row.Table, field.Name, value, row.Id.ToString()))
                throw new RuleError($"{field.Name} is already in use.", code: "duplicate", fieldName: field.Name);

            row.Values[field.Name] = value;
        }
    }
}
