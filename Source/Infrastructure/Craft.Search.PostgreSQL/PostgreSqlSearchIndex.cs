using System.Collections.Immutable;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace Craft.Search.PostgreSQL;

public sealed class PostgreSqlSearchIndex(NpgsqlDataSource source) : SearchIndex
{
    public override SearchSyntax Syntax => SearchSyntax.WebSearch;

    #region Schema

    public const string SchemaSql = """
        CREATE EXTENSION IF NOT EXISTS pg_trgm;
        CREATE TABLE IF NOT EXISTS craft_search_v1 (
            scope text COLLATE "C" NOT NULL,
            kind text COLLATE "C" NOT NULL,
            id text COLLATE "C" NOT NULL,
            revision bigint NOT NULL,
            permission text COLLATE "C",
            title text NOT NULL,
            body text NOT NULL,
            words tsvector GENERATED ALWAYS AS (
                setweight(to_tsvector('simple'::regconfig, title), 'A') ||
                setweight(to_tsvector('simple'::regconfig, body), 'B')
            ) STORED,
            PRIMARY KEY (scope, kind, id)
        );
        ALTER TABLE craft_search_v1 ADD COLUMN IF NOT EXISTS fields jsonb NOT NULL DEFAULT '{}';
        ALTER TABLE craft_search_v1 ADD COLUMN IF NOT EXISTS coordinates real[];
        ALTER TABLE craft_search_v1 ADD COLUMN IF NOT EXISTS model text COLLATE "C";
        CREATE INDEX IF NOT EXISTS craft_search_fields ON craft_search_v1 USING gin (fields);
        CREATE INDEX IF NOT EXISTS craft_search_words ON craft_search_v1 USING gin (words);
        CREATE INDEX IF NOT EXISTS craft_search_title ON craft_search_v1 USING gin (title gin_trgm_ops);
        CREATE INDEX IF NOT EXISTS craft_search_prefix ON craft_search_v1 USING gin (to_tsvector('simple', title));
        """;

    public const string VectorSchemaSql = """
        CREATE EXTENSION IF NOT EXISTS vector;
        ALTER TABLE craft_search_v1 ADD COLUMN IF NOT EXISTS embedding vector
            GENERATED ALWAYS AS (coordinates::vector) STORED;
        """;

    public async Task InitializeVectorsAsync(CancellationToken token = default)
    {
        await InitializeAsync(token);
        await using NpgsqlCommand command = source.CreateCommand(VectorSchemaSql);
        await command.ExecuteNonQueryAsync(token);
    }

    public async Task InitializeAsync(CancellationToken token = default)
    {
        await using NpgsqlCommand command = source.CreateCommand(SchemaSql);
        await command.ExecuteNonQueryAsync(token);
    }

    #endregion

    #region Methods

    protected override async Task WriteAsync(SearchChange change, CancellationToken token)
    {
        await using NpgsqlCommand command = source.CreateCommand("""
            INSERT INTO craft_search_v1 (scope, kind, id, revision, permission, title, body, fields, model, coordinates)
            VALUES (@scope, @kind, @id, @revision, @permission, @title, @body, @fields, @model, @coordinates)
            ON CONFLICT (scope, kind, id) DO UPDATE SET
                revision = excluded.revision, permission = excluded.permission,
                title = excluded.title, body = excluded.body, fields = excluded.fields,
                model = excluded.model, coordinates = excluded.coordinates
            WHERE craft_search_v1.revision < excluded.revision
            """);
        SearchVector? vector = change.Content?.Vector;
        command.Parameters.AddWithValue("model", NpgsqlDbType.Text, (object?)vector?.Model ?? DBNull.Value);
        command.Parameters.AddWithValue("coordinates", NpgsqlDbType.Array | NpgsqlDbType.Real,
            vector is null ? DBNull.Value : vector.Values.ToArray());
        command.Parameters.AddWithValue("scope", change.Key.Scope);
        command.Parameters.AddWithValue("kind", change.Key.Kind);
        command.Parameters.AddWithValue("fields", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(change.Content?.Fields ?? ImmutableDictionary<string, string>.Empty));
        command.Parameters.AddWithValue("id", change.Key.Id);
        command.Parameters.AddWithValue("revision", change.Revision);
        command.Parameters.AddWithValue("permission", NpgsqlDbType.Text, (object?)change.Content?.Permission ?? DBNull.Value);
        command.Parameters.AddWithValue("title", change.Content?.Title ?? "");
        command.Parameters.AddWithValue("body", change.Content?.Body ?? "");
        await command.ExecuteNonQueryAsync(token);
    }

    protected override async Task<IReadOnlyList<Candidate>> FindAsync(string scope, string[] permissions,
        SearchQuery query, CancellationToken token)
    {
        const string semantic = """
            SELECT kind, id, revision, permission, title, similarity AS score, fields
            FROM craft_search_v1
            CROSS JOIN LATERAL (
                SELECT CASE WHEN model = @model AND vector_dims(embedding) = cardinality(@vector)
                    THEN 1 - (embedding <=> @vector::vector) END AS similarity
            ) AS ranked
            WHERE similarity > 0
            """;
        const string search = """
            SELECT kind, id, revision, permission, title,
                (ts_rank_cd(words, q) + CASE WHEN lower(title) = lower(@text) THEN 4 ELSE 0 END
                 + CASE WHEN @fuzzy THEN word_similarity(@text, title) * 0.2 ELSE 0 END)::float8 AS score, fields
            FROM craft_search_v1, websearch_to_tsquery('simple', @text) AS q
            WHERE (words @@ q OR (@fuzzy AND (@text <% title OR title % @text)))
            """;
        const string suggest = """
            SELECT kind, id, revision, permission, title,
                ts_rank_cd(to_tsvector('simple', title), q)::float8 AS score, fields
            FROM craft_search_v1, to_tsquery('simple', @text) AS q
            WHERE to_tsvector('simple', title) @@ q
            """;
        const string filter = """

            AND fields @> @filters AND scope = @scope AND permission = ANY(@permissions) AND (@kind IS NULL OR kind = @kind)
            ORDER BY score DESC, kind, id LIMIT 256
            """;

        string sql = query.Vector is not null ? semantic : query.Suggest ? suggest : search;
        await using NpgsqlCommand command = source.CreateCommand(sql + filter);
        if (query.Vector is SearchVector vector)
        {
            command.Parameters.AddWithValue("model", vector.Model);
            command.Parameters.AddWithValue("vector", vector.Values.ToArray());
        }
        else
        {
            string text = query.Suggest ? string.Join(" & ", Words(query.Text).Select(term => term + ":*")) : query.Text;
            command.Parameters.AddWithValue("text", text);
            if (!query.Suggest)
                command.Parameters.AddWithValue("fuzzy", text.Length >= 4 && text.All(char.IsLetterOrDigit));
        }
        command.Parameters.AddWithValue("filters", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(query.Filters));
        command.Parameters.AddWithValue("scope", scope);
        command.Parameters.AddWithValue("permissions", permissions);
        command.Parameters.AddWithValue("kind", NpgsqlDbType.Text, (object?)query.Kind ?? DBNull.Value);

        List<Candidate> matches = [];
        await using NpgsqlDataReader rows = await command.ExecuteReaderAsync(token);
        while (await rows.ReadAsync(token))
        {
            SearchKey key = new(scope, rows.GetString(0), rows.GetString(1));
            SearchHit hit = new(key, rows.GetInt64(2), rows.GetString(4), rows.GetDouble(5))
            {
                Fields = JsonSerializer.Deserialize<ImmutableDictionary<string, string>>(rows.GetString(6))!
            };
            matches.Add(new(hit, rows.GetString(3)));
        }

        return matches;
    }

    #endregion
}
