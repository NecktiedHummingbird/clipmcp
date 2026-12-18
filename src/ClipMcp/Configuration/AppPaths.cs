namespace ClipMcp.Configuration;

/// <summary>
/// Resolves where clipmcp keeps its data (history database, config file).
/// </summary>
/// <remarks>
/// Linux:   $XDG_DATA_HOME/clipmcp or ~/.local/share/clipmcp
/// macOS:   ~/Library/Application Support/clipmcp
/// Windows: %LOCALAPPDATA%\clipmcp
/// The environment variable CLIPMCP_DATA_DIR overrides all of them.
/// </remarks>
public static class AppPaths
{
    public const string DataDirOverrideVariable = "CLIPMCP_DATA_DIR";

    public static string DataDirectory { get; } = ResolveDataDirectory();

    public static string DatabasePath => Path.Combine(DataDirectory, "history.db");

    public static string ConfigPath => Path.Combine(DataDirectory, "config.json");

    /// <summary>Unix domain socket on which the host accepts requests from MCP satellites.</summary>
    public static string SocketPath => Path.Combine(DataDirectory, "host.sock");

    /// <summary>Held exclusively by the running host (single instance).</summary>
    public static string LockPath => Path.Combine(DataDirectory, "host.lock");

    /// <summary>Output of a host started in the background.</summary>
    public static string LogPath => Path.Combine(DataDirectory, "host.log");

    /// <summary>Creates the data directory, readable for the current user only (it holds the IPC socket).</summary>
    public static void EnsureDataDirectoryExists()
    {
        Directory.CreateDirectory(DataDirectory);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(DataDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static string ResolveDataDirectory()
    {
        var overrideDir = Environment.GetEnvironmentVariable(DataDirOverrideVariable);
        if (!string.IsNullOrWhiteSpace(overrideDir))
        {
            return Path.GetFullPath(overrideDir);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        string baseDir;
        if (OperatingSystem.IsWindows())
        {
            baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }
        else if (OperatingSystem.IsMacOS())
        {
            baseDir = Path.Combine(home, "Library", "Application Support");
        }
        else
        {
            var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            baseDir = string.IsNullOrWhiteSpace(xdgDataHome)
                ? Path.Combine(home, ".local", "share")
                : xdgDataHome;
        }

        return Path.Combine(baseDir, "clipmcp");
    }
}
