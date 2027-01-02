using System.Text.Json;
using Craft.Search.Advanced;
using Npgsql;
using NpgsqlTypes;

namespace Craft.Search.PostgreSQL;

public sealed class PostgreSqlSavedSearchStore(NpgsqlDataSource source) : ISavedSearchStore
{
    public const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS craft_saved_search_v1 (
            scope text COLLATE "C" NOT NULL,
            subject text COLLATE "C" NOT NULL,
            id uuid NOT NULL,
            version integer NOT NULL,
            snapshot jsonb NOT NULL,
            PRIMARY KEY (scope, subject, id)
        );
        """;

    public async Task<IReadOnlyList<SavedSearch>> ListAsync(SearchOwner owner, CancellationToken token = default)
    {
        await using NpgsqlCommand command = Command(owner, """
            SELECT snapshot FROM craft_saved_search_v1 WHERE scope=@scope AND subject=@subject ORDER BY id
            """);
        List<SavedSearch> items = [];
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
            items.Add(JsonSerializer.Deserialize<SavedSearch>(reader.GetString(0))!);
        return items;
    }

    public async Task<bool> TrySaveAsync(SearchOwner owner, SavedSearch item, CancellationToken token = default)
    {
        await using NpgsqlCommand command = Command(owner, item.Version == 1 ? """
            INSERT INTO craft_saved_search_v1 (scope, subject, id, version, snapshot)
            VALUES (@scope, @subject, @id, @version, @snapshot) ON CONFLICT DO NOTHING
            """ : """
            UPDATE craft_saved_search_v1 SET version=@version, snapshot=@snapshot
            WHERE scope=@scope AND subject=@subject AND id=@id AND version=@version-1
            """);
        command.Parameters.AddWithValue("id", item.Id);
        command.Parameters.AddWithValue("version", item.Version);
        command.Parameters.AddWithValue("snapshot", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(item));
        return await command.ExecuteNonQueryAsync(token) == 1;
    }

    public async Task DeleteAsync(SearchOwner owner, Guid id, CancellationToken token = default)
    {
        await using NpgsqlCommand command = Command(owner, """
            DELETE FROM craft_saved_search_v1 WHERE scope=@scope AND subject=@subject AND id=@id
            """);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(token);
    }

    private NpgsqlCommand Command(SearchOwner owner, string sql)
    {
        owner.Validate();
        NpgsqlCommand command = source.CreateCommand(sql);
        command.Parameters.AddWithValue("scope", owner.Scope);
        command.Parameters.AddWithValue("subject", owner.Subject);
        return command;
    }
}
