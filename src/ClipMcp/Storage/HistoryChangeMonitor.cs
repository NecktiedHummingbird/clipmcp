using Microsoft.Data.Sqlite;

namespace ClipMcp.Storage;

/// <summary>
/// Detects commits made by any other connection or process, using SQLite's
/// <c>PRAGMA data_version</c>. Cheap enough to poll a few times per second.
/// </summary>
public sealed class HistoryChangeMonitor : IDisposable
{
    private readonly SqliteConnection _connection;
    private long _lastVersion;

    internal HistoryChangeMonitor(string connectionString)
    {
        _connection = new SqliteConnection(connectionString);
        _connection.Open();
        _lastVersion = ReadVersion();
    }

    /// <summary>True if the database changed since the previous call.</summary>
    public bool HasChanged()
    {
        var version = ReadVersion();
        if (version == _lastVersion)
        {
            return false;
        }

        _lastVersion = version;
        return true;
    }

    public void Dispose() => _connection.Dispose();

    private long ReadVersion()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "PRAGMA data_version;";
        return (long)command.ExecuteScalar()!;
    }
}
