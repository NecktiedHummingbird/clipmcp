namespace ClipMcp.Storage;

/// <summary>SQL schema of the history database. Bump <see cref="Version"/> and add a migration when changing it.</summary>
internal static class Schema
{
    public const int Version = 3;

    public const string CreateV1 = """
        CREATE TABLE IF NOT EXISTS entries (
            id            INTEGER PRIMARY KEY AUTOINCREMENT, -- AUTOINCREMENT: ids are never reused
            title         TEXT    NOT NULL,
            kind          INTEGER NOT NULL,                  -- ClipKind
            text          TEXT,
            html          TEXT,
            image_width   INTEGER,
            image_height  INTEGER,
            size_bytes    INTEGER NOT NULL,
            agent         TEXT,
            session       TEXT,
            cwd           TEXT,
            created_at    INTEGER NOT NULL,                  -- unix milliseconds
            last_used_at  INTEGER,
            pinned        INTEGER NOT NULL DEFAULT 0
        );

        CREATE INDEX IF NOT EXISTS ix_entries_agent   ON entries(agent);
        CREATE INDEX IF NOT EXISTS ix_entries_session ON entries(session);

        -- Image bytes live in their own table so listing entries never touches them.
        CREATE TABLE IF NOT EXISTS blobs (
            entry_id  INTEGER PRIMARY KEY REFERENCES entries(id) ON DELETE CASCADE,
            data      BLOB NOT NULL
        );

        -- Full-text index over title and content, kept in sync by triggers.
        CREATE VIRTUAL TABLE IF NOT EXISTS entries_fts USING fts5(
            title, text, html,
            content = 'entries', content_rowid = 'id',
            tokenize = 'unicode61 remove_diacritics 2'
        );

        CREATE TRIGGER IF NOT EXISTS entries_ai AFTER INSERT ON entries BEGIN
            INSERT INTO entries_fts(rowid, title, text, html) VALUES (new.id, new.title, new.text, new.html);
        END;

        CREATE TRIGGER IF NOT EXISTS entries_ad AFTER DELETE ON entries BEGIN
            INSERT INTO entries_fts(entries_fts, rowid, title, text, html) VALUES ('delete', old.id, old.title, old.text, old.html);
        END;

        CREATE TRIGGER IF NOT EXISTS entries_au AFTER UPDATE OF title, text, html ON entries BEGIN
            INSERT INTO entries_fts(entries_fts, rowid, title, text, html) VALUES ('delete', old.id, old.title, old.text, old.html);
            INSERT INTO entries_fts(rowid, title, text, html) VALUES (new.id, new.title, new.text, new.html);
        END;
        """;

    /// <summary>
    /// Readable session names. Shown is the first one set: the user's (history UI), the agent's
    /// (copy_to_clipboard sessionName), or the automatic one (folder and time of the first copy).
    /// </summary>
    public const string CreateV2 = """
        CREATE TABLE IF NOT EXISTS sessions (
            id          TEXT PRIMARY KEY,
            auto_name   TEXT NOT NULL,
            agent_name  TEXT,
            user_name   TEXT
        );
        """;

    /// <summary>
    /// When a session lost its last entry (unix milliseconds), or null while it has entries.
    /// Sessions empty for longer than the configured time are removed (<c>HistoryStore.SweepEmptySessions</c>).
    /// </summary>
    public const string CreateV3 = """
        ALTER TABLE sessions ADD COLUMN empty_since INTEGER;
        """;

    /// <summary>SQL expression for the name shown for session row alias <c>s</c>.</summary>
    public const string SessionDisplayName = "coalesce(s.user_name, s.agent_name, s.auto_name)";
}
