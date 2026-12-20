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

    /// <summary>
    /// How long a session without entries keeps its row (and so a name the user gave it, should the
    /// agent copy again in it): <see cref="TimeSpan.Zero"/> removes it right away, null never.
    /// </summary>
    public TimeSpan? EmptySessionRetention { get; set; }

    /// <summary>Removes the oldest unpinned entries beyond <see cref="MaxEntries"/>.</summary>
    public void Prune()
    {
        using var connection = Open();
        Prune(connection);
        SweepEmptySessions(connection);
    }

    /// <summary>
    /// Notes when sessions lost their last entry and removes those empty for longer than
    /// <see cref="EmptySessionRetention"/>. Runs after every deletion and periodically in the host.
    /// </summary>
    public void SweepEmptySessions()
    {
        using var connection = Open();
        SweepEmptySessions(connection);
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

        if (clip.Session is not null)
        {
            RecordSession(connection, clip.Session, clip.SessionName, clip.WorkingDirectory, _time.GetUtcNow());
        }

        Prune(connection);
        SweepEmptySessions(connection);
        transaction.Commit();

        return Get(id)!;
    }

    public ClipEntry? Get(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT e.id, e.title, e.kind, e.text, e.html, e.image_width, e.image_height, e.size_bytes,
                   e.agent, e.session, e.cwd, e.created_at, coalesce(e.last_used_at, e.created_at), e.pinned, {Schema.SessionDisplayName}
            FROM entries e LEFT JOIN sessions s ON s.id = e.session
            WHERE e.id = $id;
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
            LastUsedAt = FromUnixMs(reader.GetInt64(12)),
            Pinned = reader.GetInt64(13) != 0,
            SessionName = GetNullableString(reader, 14),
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

        var sql = new StringBuilder($"""
            SELECT e.id, e.title, e.kind, substr(coalesce(e.text, e.html, ''), 1, 600), e.image_width, e.image_height,
                   e.size_bytes, e.agent, e.session, e.cwd, e.created_at, coalesce(e.last_used_at, e.created_at), e.pinned, {Schema.SessionDisplayName}
            FROM entries e LEFT JOIN sessions s ON s.id = e.session
            WHERE 1 = 1
            """);

        var ftsQuery = BuildFtsQuery(query.Search);
        if (ftsQuery is not null)
        {
            // Content and title through the full-text index; the session name as plain text.
            sql.Append($" AND (e.id IN (SELECT rowid FROM entries_fts WHERE entries_fts MATCH $fts) OR {Schema.SessionDisplayName} LIKE $like ESCAPE '\\')");
            command.Parameters.AddWithValue("$fts", ftsQuery);
            command.Parameters.AddWithValue("$like", "%" + EscapeLike(query.Search!.Trim()) + "%");
        }

        AddFilter(sql, command, "e.agent = $agent", "$agent", query.Agent);
        AddFilter(sql, command, "e.session = $session", "$session", query.Session);
        AddFilter(sql, command, "e.kind = $kind", "$kind", query.Kind is { } kind ? (int)kind : null);
        AddFilter(sql, command, "e.created_at >= $from", "$from", query.From?.ToUnixTimeMilliseconds());
        AddFilter(sql, command, "e.created_at <= $to", "$to", query.To?.ToUnixTimeMilliseconds());
        AddFilter(sql, command, "e.id < $before", "$before", query.BeforeId);
        if (query.PinnedOnly)
        {
            sql.Append(" AND e.pinned = 1");
        }

        sql.Append(" ORDER BY e.id DESC LIMIT $limit;");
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
                LastUsedAt = FromUnixMs(reader.GetInt64(11)),
                Pinned = reader.GetInt64(12) != 0,
                SessionName = GetNullableString(reader, 13),
            });
        }

        return result;
    }

    /// <summary>Distinct agents and sessions (most recently used first), for filter drop-downs.</summary>
    public (IReadOnlyList<string> Agents, IReadOnlyList<SessionInfo> Sessions) GetFacets()
    {
        using var connection = Open();

        var agents = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT agent FROM entries WHERE agent IS NOT NULL
                GROUP BY agent ORDER BY max(id) DESC LIMIT 100;
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                agents.Add(reader.GetString(0));
            }
        }

        var sessions = new List<SessionInfo>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"""
                SELECT e.session, {Schema.SessionDisplayName}, s.user_name IS NOT NULL
                FROM entries e LEFT JOIN sessions s ON s.id = e.session
                WHERE e.session IS NOT NULL
                GROUP BY e.session ORDER BY max(e.id) DESC LIMIT 100;
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                sessions.Add(new SessionInfo(reader.GetString(0), GetNullableString(reader, 1), reader.GetInt64(2) != 0));
            }
        }

        return (agents, sessions);
    }

    /// <summary>Sets the user's name for a session; null or blank removes it (the agent's or automatic name shows again).</summary>
    /// <returns>False if the session is unknown.</returns>
    public bool RenameSession(string session, string? name)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE sessions SET user_name = $name WHERE id = $id;";
        command.Parameters.AddWithValue("$id", session);
        command.Parameters.AddWithValue("$name", string.IsNullOrWhiteSpace(name) ? DBNull.Value : SessionNames.Normalize(name));
        return command.ExecuteNonQuery() > 0;
    }

    public bool SetPinned(long id, bool pinned) =>
        Execute("UPDATE entries SET pinned = $value WHERE id = $id;", id, pinned ? 1 : 0) > 0;

    public bool MarkUsed(long id) =>
        Execute("UPDATE entries SET last_used_at = $value WHERE id = $id;", id, _time.GetUtcNow().ToUnixTimeMilliseconds()) > 0;

    public bool Delete(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM entries WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        var deleted = command.ExecuteNonQuery() > 0;
        if (deleted)
        {
            SweepEmptySessions(connection);
        }

        return deleted;
    }

    /// <summary>Pins or unpins the given entries in one transaction (one change for the UI).</summary>
    /// <returns>The number of entries found; ids that do not exist are skipped.</returns>
    public int SetPinned(IReadOnlyCollection<long> ids, bool pinned)
    {
        var found = 0;
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE entries SET pinned = $value WHERE id = $id;";
        command.Parameters.AddWithValue("$value", pinned ? 1 : 0);
        var id = command.Parameters.Add("$id", SqliteType.Integer);
        foreach (var value in ids.Distinct())
        {
            id.Value = value;
            found += command.ExecuteNonQuery();
        }

        transaction.Commit();
        return found;
    }

    /// <summary>Deletes the given entries in one transaction (one change for the UI) and frees the space.</summary>
    /// <returns>The number of deleted entries; ids that do not exist are skipped.</returns>
    public int Delete(IReadOnlyCollection<long> ids)
    {
        var deleted = 0;
        using (var connection = Open())
        using (var transaction = connection.BeginTransaction())
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM entries WHERE id = $id;";
            var id = command.Parameters.Add("$id", SqliteType.Integer);
            foreach (var value in ids.Distinct())
            {
                id.Value = value;
                deleted += command.ExecuteNonQuery();
            }

            SweepEmptySessions(connection);
            transaction.Commit();
        }

        if (deleted > 0)
        {
            Compact();
        }

        return deleted;
    }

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
            SweepEmptySessions(connection);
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
        var version = ReadUserVersion(connection);
        if (version < 1)
        {
            Execute(connection, Schema.CreateV1);
        }

        if (version < 2)
        {
            Execute(connection, Schema.CreateV2);
        }

        if (version < 3)
        {
            Execute(connection, Schema.CreateV3);
        }

        if (version < 2)
        {
            BackfillSessions(connection); // writes sessions rows, so after the last column was added
        }

        Execute(connection, $"PRAGMA user_version = {Schema.Version};");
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

    private void SweepEmptySessions(SqliteConnection connection)
    {
        const string isEmpty = "NOT EXISTS (SELECT 1 FROM entries e WHERE e.session = sessions.id)";
        var now = _time.GetUtcNow().ToUnixTimeMilliseconds();
        using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE sessions SET empty_since = $now WHERE empty_since IS NULL AND {isEmpty};";
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();

        if (EmptySessionRetention is { } retention)
        {
            command.CommandText = $"DELETE FROM sessions WHERE empty_since <= $cutoff AND {isEmpty};";
            command.Parameters.AddWithValue("$cutoff", now - (long)retention.TotalMilliseconds);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>Makes sure the session has a row (with its automatic name) and stores the agent's name.</summary>
    private void RecordSession(SqliteConnection connection, string session, string? agentName, string? workingDirectory, DateTimeOffset time)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO sessions (id, auto_name, agent_name) VALUES ($id, $auto, $agent)
            ON CONFLICT(id) DO UPDATE SET agent_name = coalesce(excluded.agent_name, agent_name), empty_since = NULL;
            """;
        command.Parameters.AddWithValue("$id", session);
        command.Parameters.AddWithValue("$auto", SessionNames.Automatic(workingDirectory, time, _time.LocalTimeZone));
        command.Parameters.AddWithValue("$agent", string.IsNullOrWhiteSpace(agentName) ? DBNull.Value : SessionNames.Normalize(agentName));
        command.ExecuteNonQuery();
    }

    /// <summary>Migration to v2: automatic names for sessions recorded before names existed.</summary>
    private void BackfillSessions(SqliteConnection connection)
    {
        var sessions = new List<(string Id, string? Cwd, long CreatedAt)>();
        using (var command = connection.CreateCommand())
        {
            // The first entry of each session gives folder and time (SQLite takes the other
            // columns from the row with the minimum).
            command.CommandText = "SELECT session, cwd, min(created_at) FROM entries WHERE session IS NOT NULL GROUP BY session;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                sessions.Add((reader.GetString(0), GetNullableString(reader, 1), reader.GetInt64(2)));
            }
        }

        foreach (var (id, cwd, createdAt) in sessions)
        {
            RecordSession(connection, id, null, cwd, FromUnixMs(createdAt));
        }
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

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
