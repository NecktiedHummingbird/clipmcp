using System.Text;
using ClipMcp.Model;
using Microsoft.Data.Sqlite;

namespace ClipMcp.Storage;

/// <summary>
/// Clipboard history in a SQLite database. Safe to use from several processes at once
/// (every agent session runs its own MCP server process, plus the UI process):
/// WAL journal mode lets readers and one writer work in parallel, and writers wait
/// for each other instead of failing.
/// </summary>
public sealed class HistoryStore
{
    private const int PreviewLength = 200;

    private readonly string _connectionString;
    private readonly TimeProvider _time;

    public HistoryStore(string databasePath, int maxEntries, TimeProvider? timeProvider = null)
    {
        DatabasePath = databasePath;
        MaxEntries = maxEntries;
        _time = timeProvider ?? TimeProvider.System;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
            // Seconds a command waits while another process holds the write lock.
            DefaultTimeout = 15,
        }.ToString();

        Initialize();
    }

    public string DatabasePath { get; }

    /// <summary>Unpinned entries kept; can be changed while running (call <see cref="Prune()"/> after lowering it).</summary>
    public int MaxEntries { get; set; }

    /// <summary>Removes the oldest unpinned entries beyond <see cref="MaxEntries"/>.</summary>
    public void Prune()
    {
        using var connection = Open();
        Prune(connection);
    }

    public ClipEntry Add(NewClip clip)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: false);

        long id;
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = """
                INSERT INTO entries (title, kind, text, html, image_width, image_height, size_bytes,
                                     agent, session, cwd, created_at)
                VALUES ($title, $kind, $text, $html, $width, $height, $size,
                        $agent, $session, $cwd, $createdAt)
                RETURNING id;
                """;
            insert.Parameters.AddWithValue("$title", clip.Title);
            insert.Parameters.AddWithValue("$kind", (int)clip.Kind);
            insert.Parameters.AddWithValue("$text", (object?)clip.Text ?? DBNull.Value);
            insert.Parameters.AddWithValue("$html", (object?)clip.Html ?? DBNull.Value);
            insert.Parameters.AddWithValue("$width", (object?)clip.ImageWidth ?? DBNull.Value);
            insert.Parameters.AddWithValue("$height", (object?)clip.ImageHeight ?? DBNull.Value);
            insert.Parameters.AddWithValue("$size", clip.SizeBytes);
            insert.Parameters.AddWithValue("$agent", (object?)clip.Agent ?? DBNull.Value);
            insert.Parameters.AddWithValue("$session", (object?)clip.Session ?? DBNull.Value);
            insert.Parameters.AddWithValue("$cwd", (object?)clip.WorkingDirectory ?? DBNull.Value);
            insert.Parameters.AddWithValue("$createdAt", _time.GetUtcNow().ToUnixTimeMilliseconds());
            id = (long)insert.ExecuteScalar()!;
        }

        if (clip.Png is not null)
        {
            using var blob = connection.CreateCommand();
            blob.CommandText = "INSERT INTO blobs (entry_id, data) VALUES ($id, $data);";
            blob.Parameters.AddWithValue("$id", id);
            blob.Parameters.Add("$data", SqliteType.Blob).Value = clip.Png;
            blob.ExecuteNonQuery();
        }

        Prune(connection);
        transaction.Commit();

        return Get(id)!;
    }

    public ClipEntry? Get(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, title, kind, text, html, image_width, image_height, size_bytes,
                   agent, session, cwd, created_at, last_used_at, pinned
            FROM entries WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new ClipEntry
        {
            Id = reader.GetInt64(0),
            Title = reader.GetString(1),
            Kind = (ClipKind)reader.GetInt32(2),
            Text = GetNullableString(reader, 3),
            Html = GetNullableString(reader, 4),
            ImageWidth = GetNullableInt(reader, 5),
            ImageHeight = GetNullableInt(reader, 6),
            SizeBytes = reader.GetInt64(7),
            Agent = GetNullableString(reader, 8),
            Session = GetNullableString(reader, 9),
            WorkingDirectory = GetNullableString(reader, 10),
            CreatedAt = FromUnixMs(reader.GetInt64(11)),
            LastUsedAt = reader.IsDBNull(12) ? null : FromUnixMs(reader.GetInt64(12)),
            Pinned = reader.GetInt64(13) != 0,
        };
    }

    /// <summary>PNG bytes of an image entry, or null if the entry has no image.</summary>
    public byte[]? GetImage(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT data FROM blobs WHERE entry_id = $id;";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() as byte[];
    }

    /// <summary>Newest entries first, filtered by <paramref name="query"/>.</summary>
    public IReadOnlyList<ClipSummary> List(HistoryQuery query)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        var sql = new StringBuilder("""
            SELECT id, title, kind, substr(coalesce(text, html, ''), 1, 600), image_width, image_height,
                   size_bytes, agent, session, cwd, created_at, last_used_at, pinned
            FROM entries
            WHERE 1 = 1
            """);

        var ftsQuery = BuildFtsQuery(query.Search);
        if (ftsQuery is not null)
        {
            sql.Append(" AND id IN (SELECT rowid FROM entries_fts WHERE entries_fts MATCH $fts)");
            command.Parameters.AddWithValue("$fts", ftsQuery);
        }

        AddFilter(sql, command, "agent = $agent", "$agent", query.Agent);
        AddFilter(sql, command, "session = $session", "$session", query.Session);
        AddFilter(sql, command, "kind = $kind", "$kind", query.Kind is { } kind ? (int)kind : null);
        AddFilter(sql, command, "created_at >= $from", "$from", query.From?.ToUnixTimeMilliseconds());
        AddFilter(sql, command, "created_at <= $to", "$to", query.To?.ToUnixTimeMilliseconds());
        AddFilter(sql, command, "id < $before", "$before", query.BeforeId);
        if (query.PinnedOnly)
        {
            sql.Append(" AND pinned = 1");
        }

        sql.Append(" ORDER BY id DESC LIMIT $limit;");
        command.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 500));
        command.CommandText = sql.ToString();

        var result = new List<ClipSummary>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new ClipSummary
            {
                Id = reader.GetInt64(0),
                Title = reader.GetString(1),
                Kind = (ClipKind)reader.GetInt32(2),
                Preview = MakePreview(reader.GetString(3)),
                ImageWidth = GetNullableInt(reader, 4),
                ImageHeight = GetNullableInt(reader, 5),
                SizeBytes = reader.GetInt64(6),
                Agent = GetNullableString(reader, 7),
                Session = GetNullableString(reader, 8),
                WorkingDirectory = GetNullableString(reader, 9),
                CreatedAt = FromUnixMs(reader.GetInt64(10)),
                LastUsedAt = reader.IsDBNull(11) ? null : FromUnixMs(reader.GetInt64(11)),
                Pinned = reader.GetInt64(12) != 0,
            });
        }

        return result;
    }

    /// <summary>Distinct agents and sessions (most recently used first), for filter drop-downs.</summary>
    public (IReadOnlyList<string> Agents, IReadOnlyList<string> Sessions) GetFacets()
    {
        using var connection = Open();
        return (Distinct(connection, "agent"), Distinct(connection, "session"));

        static IReadOnlyList<string> Distinct(SqliteConnection connection, string column)
        {
            using var command = connection.CreateCommand();
            // column is one of two constants above, never user input.
            command.CommandText = $"""
                SELECT {column} FROM entries WHERE {column} IS NOT NULL
                GROUP BY {column} ORDER BY max(id) DESC LIMIT 100;
                """;
            var values = new List<string>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                values.Add(reader.GetString(0));
            }

            return values;
        }
    }

    public bool SetPinned(long id, bool pinned) =>
        Execute("UPDATE entries SET pinned = $value WHERE id = $id;", id, pinned ? 1 : 0) > 0;

    public bool MarkUsed(long id) =>
        Execute("UPDATE entries SET last_used_at = $value WHERE id = $id;", id, _time.GetUtcNow().ToUnixTimeMilliseconds()) > 0;

    public bool Delete(long id) =>
        Execute("DELETE FROM entries WHERE id = $id;", id, null) > 0;

    /// <summary>Deletes every entry, or every unpinned one, and frees the space.</summary>
    /// <returns>The number of deleted entries.</returns>
    public int DeleteAll(bool keepPinned)
    {
        int deleted;
        using (var connection = Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = keepPinned ? "DELETE FROM entries WHERE pinned = 0;" : "DELETE FROM entries;";
            deleted = command.ExecuteNonQuery();
        }

        if (deleted > 0)
        {
            Compact(); // a bulk delete can free a lot (images); give it back right away
        }

        return deleted;
    }

    /// <summary>Gives space freed by deleted entries back to the file system.</summary>
    public void Compact()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA incremental_vacuum;";
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Opens a dedicated connection whose <c>PRAGMA data_version</c> changes whenever another
    /// connection (any process) commits. Used for live updates in the UI.
    /// </summary>
    public HistoryChangeMonitor CreateChangeMonitor() =>
        new(new SqliteConnectionStringBuilder(_connectionString) { Pooling = false, Mode = SqliteOpenMode.ReadOnly }.ToString());

    /// <summary>
    /// Turns free text into a safe FTS5 query: every word becomes a quoted prefix term,
    /// all terms must match. Returns null when there is nothing to search for.
    /// </summary>
    internal static string? BuildFtsQuery(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return null;
        }

        var terms = search
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(word => "\"" + word.Replace("\"", "\"\"") + "\"*");

        return string.Join(' ', terms);
    }

    internal static string MakePreview(string content)
    {
        var builder = new StringBuilder(Math.Min(content.Length, PreviewLength));
        var lastWasSpace = false;
        foreach (var c in content)
        {
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                lastWasSpace = true;
            }
            else
            {
                builder.Append(c);
                lastWasSpace = false;
            }

            if (builder.Length >= PreviewLength)
            {
                builder.Append('…');
                break;
            }
        }

        return builder.ToString().TrimEnd();
    }

    private void Initialize()
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(DatabasePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var connection = Open();
        if (ReadUserVersion(connection) >= Schema.Version)
        {
            return;
        }

        // auto_vacuum must be set before the first table is created.
        Execute(connection, "PRAGMA auto_vacuum = INCREMENTAL;");
        Execute(connection, "PRAGMA journal_mode = WAL;");

        using var transaction = connection.BeginTransaction(deferred: false);
        if (ReadUserVersion(connection) < Schema.Version)
        {
            Execute(connection, Schema.CreateV1);
            Execute(connection, $"PRAGMA user_version = {Schema.Version};");
        }

        transaction.Commit();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void Prune(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM entries
            WHERE pinned = 0
              AND id NOT IN (SELECT id FROM entries WHERE pinned = 0 ORDER BY id DESC LIMIT $max);
            """;
        command.Parameters.AddWithValue("$max", MaxEntries);
        command.ExecuteNonQuery();
    }

    private int Execute(string sql, long id, object? value)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id);
        if (value is not null)
        {
            command.Parameters.AddWithValue("$value", value);
        }

        return command.ExecuteNonQuery();
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long ReadUserVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return (long)command.ExecuteScalar()!;
    }

    private static void AddFilter(StringBuilder sql, SqliteCommand command, string condition, string parameter, object? value)
    {
        if (value is null || value is string { Length: 0 })
        {
            return;
        }

        sql.Append(" AND ").Append(condition);
        command.Parameters.AddWithValue(parameter, value);
    }

    private static string? GetNullableString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static int? GetNullableInt(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);

    private static DateTimeOffset FromUnixMs(long value) => DateTimeOffset.FromUnixTimeMilliseconds(value);
}
