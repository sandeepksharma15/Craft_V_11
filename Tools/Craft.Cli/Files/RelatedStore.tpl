using System.Security.Claims;
using System.Text.Json;
using CraftDesk.Administration;
using CraftDesk.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CraftModules.__Entity__;

internal sealed class __Entity__Service(IServiceScopeFactory scopes, AccessPolicy access)
{
    internal bool Sharing => Rules.Tables.Any(table => table.Name == "StockTransaction" && table.Balance == "Quantity"
        && Rules.Keys(table).Any(column => column.Name == "Warehouse" && column.Target == "Warehouse")
        && Rules.Keys(table).Any(column => column.Name == "Product" && column.Target == "Product"));

    internal Task<ResultPage> ReadAsync(ClaimsPrincipal user, Browse query, CancellationToken token)
        => RunAsync(user, query.Owner, false, session => session.Read(query), token);

    internal Task<StockPage> StockAsync(ClaimsPrincipal user, Browse query, CancellationToken token)
        => RunAsync(user, query.Owner, false, session => session.Stock(query), token);

    internal Task<Entry> ApplyAsync(ClaimsPrincipal user, Change change, CancellationToken token)
        => RunAsync(user, change.Owner, true, session => session.Apply(change), token);

    internal Task<ActivityPage> HistoryAsync(ClaimsPrincipal user, int page, CancellationToken token)
        => RunAsync(user, null, false, session => session.History(page), token);

    internal Task<GrantPage> GrantsAsync(ClaimsPrincipal user, Guid warehouse, int page, CancellationToken token)
        => RunAsync(user, null, false, session => Sharing ? session.ListGrants(warehouse, page) : throw new UnauthorizedAccessException(), token, true);

    internal async Task<Recipient[]> SearchAsync(ClaimsPrincipal user, string search, CancellationToken token)
    {
        if (search.Trim().Length < 3)
            throw new RuleError("Enter at least three characters.");

        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        AccessDirectory directory = scope.ServiceProvider.GetRequiredService<AccessDirectory>();
        Overview? result = await directory.ReadAsync(user, search.Trim(), token);
        return result?.Users.Where(account => account.Id != user.FindFirstValue(ClaimTypes.NameIdentifier)
            && access.Allows(account.Role, "__Key__.read")).Select(account => new Recipient(account.Id, account.Email)).ToArray() ?? [];
    }

    internal Task GrantAsync(ClaimsPrincipal user, Grant grant, CancellationToken token)
        => RunAsync(user, null, true, session => Sharing ? session.Share(grant) : throw new UnauthorizedAccessException(), token);

    private async Task<T> RunAsync<T>(ClaimsPrincipal user, string? owner, bool write, Func<Session, T> run, CancellationToken token, bool manage = false)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.OpenConnectionAsync(token);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        connection.CreateCollation("craft_text", StringComparer.OrdinalIgnoreCase.Compare);
        connection.CreateFunction("craft_contains", (string? value, string search) =>
            value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);

        // Take the SQLite writer lock before checking grants, revisions or stock.
        using SqliteTransaction transaction = connection.BeginTransaction(deferred: !write);
        await db.Database.UseTransactionAsync(transaction, token);
        string? role = await scope.ServiceProvider.GetRequiredService<AccessDirectory>().RoleAsync(user, token);
        string actor = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
        if (!access.Allows(role, "__Key__.read") || (write || manage) && !access.Allows(role, "__Key__.write")
            || owner is not null && (!Sharing || owner == actor))
            throw new UnauthorizedAccessException();

        var session = new Session(transaction, access.Scope, actor, owner ?? actor, token);
        T result = run(session);
        token.ThrowIfCancellationRequested();
        transaction.Commit();
        return result;
    }

    private sealed class Session(SqliteTransaction transaction, string scope, string actor, string owner, CancellationToken token) : IChecks
    {
        private const string Rows = "[Module___Entity__]";
        private const string Links = "[Module___Entity___Links]";
        private const string Grants = "[Module___Entity___Grants]";
        private const string Owned = "r.Scope = $scope AND r.Account = $owner";
        private bool Shared => actor != owner;

        private SqliteCommand Command(string sql, params (string Name, object Value)[] args)
        {
            token.ThrowIfCancellationRequested();
            SqliteCommand command = transaction.Connection!.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("$scope", scope);
            command.Parameters.AddWithValue("$owner", owner);
            command.Parameters.AddWithValue("$actor", actor);
            foreach ((string name, object value) in args)
                command.Parameters.AddWithValue(name, value);

            return command;
        }

        private long Count(string sql, params (string Name, object Value)[] args)
        {
            using SqliteCommand command = Command(sql, args);
            return (long)command.ExecuteScalar()!;
        }

        private string Visible => Shared ? $"""
            AND (r.Kind = 'Product' OR
                (r.Kind IN ('Warehouse','StockTransaction') AND EXISTS (
                    SELECT 1 FROM {Grants} g WHERE g.Scope = $scope AND g.Account = $owner AND g.Member = $actor
                    AND g.Warehouse = CASE WHEN r.Kind = 'Warehouse' THEN r.Id ELSE r.Depot END)))
            """ : "";

        private void RequireGrant()
        {
            if (Shared && Count($"SELECT EXISTS(SELECT 1 FROM {Grants} WHERE Scope=$scope AND Account=$owner AND Member=$actor)") == 0)
                throw new UnauthorizedAccessException();
        }

        private static Entry Parse(string document)
            => JsonSerializer.Deserialize<Entry>(document) ?? throw new InvalidDataException("Missing document.");

        private Dictionary<string, string> Labels(IEnumerable<string> ids)
        {
            var labels = new Dictionary<string, string>();
            string[] keys = ids.Distinct().ToArray();
            if (keys.Length == 0)
                return labels;

            using SqliteCommand command = Command($"""
                SELECT r.Id, r.Caption FROM {Rows} r WHERE {Owned} {Visible}
                AND r.Id IN (SELECT value FROM json_each($ids))
                """, ("$ids", JsonSerializer.Serialize(keys)));
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
                labels.Add(reader.GetString(0), reader.GetString(1));

            return labels;
        }

        internal ResultPage Read(Browse query)
        {
            Collection table = query.Check();
            RequireGrant();
            if (Shared && (query.Link is not null && query.Table != "StockTransaction"
                || query.Sort is not null && query.Table == "Product" && query.Sort is not ("Name" or "Sku")))
                throw new UnauthorizedAccessException();

            Column sort = table.Fields.Single(column => column.Name == (query.Sort ?? table.Fields[0].Name));
            string order = sort == table.Fields[0] ? "r.Caption" : $"json_extract(r.Document,'$.Values.{sort.Name}')";
            order = sort.Numeric ? $"CAST({order} AS INTEGER)" : order + " COLLATE NOCASE";
            string direction = query.Descending ? "DESC" : "ASC";
            string where = $"{Owned} AND r.Kind=$table AND r.Removed=$removed {Visible}";
            if (Shared && query.Posting && table.Name == "Warehouse")
                where += $" AND r.Id IN (SELECT Warehouse FROM {Grants} WHERE Scope=$scope AND Account=$owner AND Member=$actor AND Permission='adjust')";
            if (query.Id.HasValue)
                where += " AND r.Id=$id";
            if (query.Selected is not null)
                where += " AND r.Id IN (SELECT value FROM json_each($selected))";
            if (query.Parent.HasValue)
                where += $" AND r.Id IN (SELECT Source FROM {Links} WHERE Scope=$scope AND Account=$owner AND Target=$parent AND Field=$link)";
            if (query.Search.Length > 0)
            {
                where += Shared && query.Table == "Product"
                    ? " AND (craft_contains(r.Caption,$term) OR craft_contains(json_extract(r.Document,'$.Values.Name'),$term))"
                    : $"""
                       AND (EXISTS (SELECT 1 FROM json_each(r.Document,'$.Values') WHERE craft_contains(value,$term))
                       OR EXISTS (SELECT 1 FROM {Links} l JOIN {Rows} t ON t.Scope=l.Scope AND t.Account=l.Account AND t.Id=l.Target
                           WHERE l.Scope=$scope AND l.Account=$owner AND l.Source=r.Id AND craft_contains(t.Caption,$term)))
                      """;
            }

            var rows = new List<Entry>();
            using (SqliteCommand command = Command($"""
                SELECT r.Document FROM {Rows} r WHERE {where}
                ORDER BY {order} {direction}, r.Id LIMIT $take OFFSET $skip
                """, ("$table", query.Table), ("$removed", query.Archived), ("$term", query.Search),
                ("$link", query.Link ?? ""), ("$parent", query.Parent.ToString()!), ("$id", query.Id.ToString()!),
                ("$selected", JsonSerializer.Serialize(query.Selected?.Split(','))), ("$take", query.Size + 1), ("$skip", query.Offset)))
            {
                using SqliteDataReader reader = command.ExecuteReader();
                while (reader.Read())
                {
                    Entry row = Parse(reader.GetString(0));
                    if (Shared && row.Table == "Product")
                        row = row with { Values = new() { ["Sku"] = row.Value("Sku"), ["Name"] = row.Value("Name") } };

                    rows.Add(row);
                }
            }

            Entry[] items = rows.Take(query.Size).ToArray();
            bool canPost = Shared && Count($"""
                SELECT EXISTS(SELECT 1 FROM {Grants} WHERE Scope=$scope AND Account=$owner AND Member=$actor AND Permission='adjust')
                """) != 0;
            return new(items, rows.Count > query.Size, Labels(items.SelectMany(Rules.Links).Select(link => link.Target)), canPost);
        }

        private static string Group(Collection table) => string.Join(" || ',' || ",
            Rules.Keys(table).Select(column => $"json_extract(r.Document,'$.Values.{column.Name}')"));

        private static string Sum(Collection table)
            => $"COALESCE(SUM(CAST(json_extract(r.Document,'$.Values.{table.Balance}') AS INTEGER)),0)";

        internal StockPage Stock(Browse query)
        {
            Collection table = query.Check();
            RequireGrant();
            if (table.Balance is null)
                throw new RuleError("Choose a ledger.", code: "query");

            var groups = new List<Balance>();
            using (SqliteCommand command = Command($"""
                SELECT {Group(table)} AS Location, {Sum(table)} FROM {Rows} r
                WHERE {Owned} AND r.Kind=$table AND r.Removed=0 {Visible}
                GROUP BY Location ORDER BY Location LIMIT $take OFFSET $skip
                """, ("$table", table.Name), ("$take", query.Size + 1), ("$skip", query.Offset)))
            {
                using SqliteDataReader reader = command.ExecuteReader();
                while (reader.Read())
                    groups.Add(new(reader.GetString(0), reader.GetInt64(1)));
            }

            Balance[] items = groups.Take(query.Size).ToArray();
            return new(items, groups.Count > query.Size, Labels(items.SelectMany(item => item.Location.Split(','))));
        }

        public bool Referenced(string id) => Count($"""
            SELECT EXISTS(SELECT 1 FROM {Links} l JOIN {Rows} r ON r.Scope=l.Scope AND r.Account=l.Account AND r.Id=l.Source
                WHERE {Owned} AND l.Target=$id AND r.Removed=0)
            """, ("$id", id)) != 0;

        public bool ValidTargets(string table, string[] ids) => Count($"""
            SELECT COUNT(*) FROM {Rows} r WHERE {Owned} AND r.Kind=$table AND r.Removed=0 {Visible}
                AND r.Id IN (SELECT value FROM json_each($ids))
            """, ("$table", table), ("$ids", JsonSerializer.Serialize(ids))) == ids.Length;

        public bool Duplicate(string table, string field, string value, string except)
        {
            string source = Rules.Table(table).Fields[0].Name == field ? "r.Caption" : "json_extract(r.Document,$path)";
            return Count($"""
                SELECT EXISTS(SELECT 1 FROM {Rows} r WHERE {Owned} AND r.Kind=$table AND r.Removed=0
                    AND {source} = $value COLLATE craft_text AND r.Id<>$except)
                """, ("$table", table), ("$path", "$.Values." + field), ("$value", value), ("$except", except)) != 0;
        }

        public bool Negative(Collection table, Entry? previous, Entry next)
        {
            foreach (string location in new[] { previous, next }.OfType<Entry>().Where(row => row.Deleted is null)
                .Select(row => Rules.Location(table, row)).Distinct())
            {
                long amount = Count($"""
                    SELECT {Sum(table)} FROM {Rows} r WHERE {Owned} AND r.Kind=$table AND r.Removed=0
                    AND r.Id<>$except AND {Group(table)}=$location
                    """, ("$table", table.Name), ("$except", next.Id.ToString()), ("$location", location));
                if (next.Deleted is null && Rules.Location(table, next) == location)
                    amount = checked(amount + Rules.Amount(table, next));
                if (amount < 0)
                    return true;
            }

            return false;
        }

        private const string Events = "[Module___Entity___History]";

        private void Append(Activity activity)
        {
            using SqliteCommand command = Command($"INSERT INTO {Events}(Scope,Account,Event) VALUES ($scope,$owner,$event)",
                ("$event", JsonSerializer.Serialize(activity)));
            command.ExecuteNonQuery();
        }

        internal ActivityPage History(int page)
        {
            if (page is < 1 or > 1000000)
                throw new RuleError("Invalid history page.");

            using SqliteCommand command = Command($"""
                SELECT Event FROM {Events} WHERE Scope=$scope AND Account=$owner
                ORDER BY Sequence DESC LIMIT 21 OFFSET $skip
                """, ("$skip", (page - 1) * 20));
            using SqliteDataReader reader = command.ExecuteReader();
            var items = new List<Activity>();
            while (reader.Read())
                items.Add(JsonSerializer.Deserialize<Activity>(reader.GetString(0))!);

            return new(items.Take(20).ToArray(), items.Count > 20);
        }

        internal GrantPage ListGrants(Guid warehouse, int page)
        {
            if (page is < 1 or > 1000000 || !ValidTargets("Warehouse", [warehouse.ToString()]))
                throw new RuleError("Check warehouse and page.", code: "grant");

            using SqliteCommand command = Command($"""
                SELECT Member, Permission FROM {Grants}
                WHERE Scope=$scope AND Account=$owner AND Warehouse=$warehouse
                ORDER BY Member LIMIT 21 OFFSET $skip
                """, ("$warehouse", warehouse.ToString()), ("$skip", (page - 1) * 20));
            using SqliteDataReader reader = command.ExecuteReader();
            var items = new List<Grant>();
            while (reader.Read())
                items.Add(new(warehouse, reader.GetString(0), reader.GetString(1)));

            return new(items.Take(20).ToArray(), items.Count > 20);
        }

        internal int Share(Grant grant)
        {
            string warehouse = grant.Warehouse.ToString();
            if (grant.Permission is not ("read" or "adjust" or "revoke") || string.IsNullOrWhiteSpace(grant.Member)
                || grant.Member == actor || !ValidTargets("Warehouse", [warehouse])
                || Count("SELECT COUNT(*) FROM AspNetUsers WHERE Id=$member", ("$member", grant.Member)) != 1)
                throw new RuleError("Check warehouse, member and permission.", code: "grant");

            using SqliteCommand previous = Command($"""
                SELECT Permission FROM {Grants} WHERE Scope=$scope AND Account=$owner AND Warehouse=$warehouse AND Member=$member
                """, ("$warehouse", warehouse), ("$member", grant.Member));
            string? before = previous.ExecuteScalar() as string;
            string? after = grant.Permission == "revoke" ? null : grant.Permission;
            if (before == after)
                return 0;

            Append(new(DateTimeOffset.UtcNow, actor, grant.Permission, "Warehouse", grant.Warehouse, null, grant.Member, before, after));
            using SqliteCommand command = Command(grant.Permission == "revoke"
                ? $"DELETE FROM {Grants} WHERE Scope=$scope AND Account=$owner AND Warehouse=$warehouse AND Member=$member"
                : $"""
                    INSERT INTO {Grants} (Scope,Account,Warehouse,Member,Permission)
                    VALUES ($scope,$owner,$warehouse,$member,$permission)
                    ON CONFLICT(Scope,Account,Warehouse,Member) DO UPDATE SET Permission=excluded.Permission
                    """, ("$warehouse", warehouse), ("$member", grant.Member), ("$permission", grant.Permission));
            return command.ExecuteNonQuery();
        }

        internal Entry Apply(Change change)
        {
            if (Shared)
            {
                if (change is not { Action: "save", Table: "StockTransaction", Id: var key, Values: not null }
                    || key != Guid.Empty || Count($"""
                        SELECT COUNT(*) FROM {Grants} WHERE Scope=$scope AND Account=$owner AND Member=$actor
                            AND Warehouse=$warehouse AND Permission='adjust'
                        """, ("$warehouse", change.Values.GetValueOrDefault("Warehouse")?.Trim() ?? "")) != 1)
                    throw new UnauthorizedAccessException();
            }

            Entry? prior = null;
            if (change.Id != Guid.Empty)
            {
                using SqliteCommand find = Command($"SELECT r.Document FROM {Rows} r WHERE {Owned} AND r.Id=$id", ("$id", change.Id.ToString()));
                if (find.ExecuteScalar() is string text)
                    prior = Parse(text);
            }

            Entry row = Rules.Apply(this, prior, change, actor);
            string id = row.Id.ToString();
            using SqliteCommand save = Command(prior is null
                ? $"INSERT INTO {Rows} (Scope,Account,Id,Revision,Document) VALUES ($scope,$owner,$id,$next,$document)"
                : $"""
                    UPDATE {Rows} SET Document=$document, Revision=$next
                    WHERE Scope=$scope AND Account=$owner AND Id=$id AND Revision=$revision
                    """, ("$id", id), ("$document", JsonSerializer.Serialize(row)), ("$next", row.Revision), ("$revision", change.Revision));
            if (save.ExecuteNonQuery() != 1)
                throw new RuleError("Record changed. Refresh and try again.", true);

            Append(Activity.Capture(prior, row, change.Action));
            if (row.Deleted is not null && row.Table == "Warehouse")
            {
                using SqliteCommand history = Command($"""
                    INSERT INTO {Events}(Scope,Account,Event)
                    SELECT Scope,Account,json_object('Time',$now,'Actor',$actor,'Action','revoke','Table','Warehouse',
                        'Record',Warehouse,'Member',Member,'Before',Permission)
                    FROM {Grants} WHERE Scope=$scope AND Account=$owner AND Warehouse=$id
                    """, ("$now", row.Updated.ToString("O")), ("$id", id));
                history.ExecuteNonQuery();
                using SqliteCommand revoke = Command($"DELETE FROM {Grants} WHERE Scope=$scope AND Account=$owner AND Warehouse=$id", ("$id", id));
                revoke.ExecuteNonQuery();
            }

            using SqliteCommand clear = Command($"DELETE FROM {Links} WHERE Scope=$scope AND Account=$owner AND Source=$id", ("$id", id));
            clear.ExecuteNonQuery();
            foreach ((string field, string target) in Rules.Links(row))
            {
                using SqliteCommand link = Command($"""
                    INSERT INTO {Links} (Scope,Account,Source,Field,Target) VALUES ($scope,$owner,$id,$field,$target)
                    """, ("$id", id), ("$field", field), ("$target", target));
                link.ExecuteNonQuery();
            }

            return row;
        }
    }
}
