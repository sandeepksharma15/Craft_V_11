using System.Globalization;
using System.Text.Json;

namespace CraftModules.Inventory;

internal sealed record Column(string Name, string? Target, bool Many, bool Required, bool Unique,
    int Length, int? Minimum, int? Maximum)
{
    public bool Numeric => Minimum.HasValue || Maximum.HasValue;
}

internal sealed record Collection(string Name, Column[] Fields, string? Balance);
internal sealed record Change(string Action, string Table, Guid Id, long Revision, Dictionary<string, string>? Values);

internal sealed record Entry(Guid Id, string Table, long Revision, Dictionary<string, string> Values,
    DateTimeOffset Created, string CreatedBy, DateTimeOffset Updated, string UpdatedBy, DateTimeOffset? Deleted)
{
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

    internal static IEnumerable<(string Location, long Total)> Balances(Collection table, IEnumerable<Entry> rows)
    {
        Column[] keys = table.Fields.Where(field => field.Target is not null && field.Required && !field.Many).ToArray();
        return rows.Where(row => row.Table == table.Name && row.Deleted is null)
            .GroupBy(row => string.Join(",", keys.Select(key => row.Value(key.Name))))
            .Select(group => (group.Key, group.Sum(row => long.Parse(row.Value(table.Balance!), CultureInfo.InvariantCulture))));
    }

    internal static Entry Apply(List<Entry> rows, Change change, string actor)
    {
        Collection table = Tables.SingleOrDefault(item => item.Name == change.Table)
            ?? throw new RuleError("Unknown collection.");
        Entry? prior = rows.SingleOrDefault(row => row.Id == change.Id && row.Table == table.Name);
        if (change.Id == Guid.Empty ? change.Revision != 0 : prior is null || prior.Revision != change.Revision)
            throw new RuleError("Record unavailable or changed. Refresh and try again.", true);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        Entry row = prior ?? new Entry(Guid.NewGuid(), table.Name, 0, [], now, actor, now, actor, null);
        row = row with { Revision = row.Revision + 1, Updated = now, UpdatedBy = actor };
        switch (change.Action)
        {
            case "archive" when prior is { Deleted: null }:
                if (rows.Any(other => other.Deleted is null && Links(other).Any(link => link.Target == row.Id.ToString())))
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
            Validate(rows, table, row);

        IEnumerable<Entry> next = rows.Where(item => item.Id != row.Id).Append(row);
        if (table.Balance is not null && Balances(table, next).Any(balance => balance.Total < 0))
            throw new RuleError("This change would make the balance negative.", code: "balance", fieldName: table.Balance);

        return row;
    }

    private static void Validate(List<Entry> rows, Collection table, Entry row)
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
                    || ids.Any(id => !rows.Any(item => item.Table == field.Target && item.Deleted is null && item.Id.ToString() == id)))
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

            if (field.Unique && value != "" && rows.Any(item => item.Id != row.Id && item.Table == row.Table
                && item.Deleted is null && value.Equals(item.Value(field.Name), StringComparison.OrdinalIgnoreCase)))
                throw new RuleError($"{field.Name} is already in use.", code: "duplicate", fieldName: field.Name);

            row.Values[field.Name] = value;
        }
    }
}
