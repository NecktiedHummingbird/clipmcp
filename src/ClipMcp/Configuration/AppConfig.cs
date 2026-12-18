using System.Text.Json;

namespace ClipMcp.Configuration;

/// <summary>
/// User settings. Read from config.json in the data directory;
/// environment variables (CLIPMCP_*) take precedence over the file.
/// </summary>
public sealed record AppConfig
{
    /// <summary>Preferred UI port when none is configured; another free port is used if it is taken.</summary>
    public const int DefaultUiPort = 47821;

    /// <summary>Maximum number of unpinned history entries. Pinned entries are never pruned.</summary>
    public int MaxEntries { get; init; } = 500;

    /// <summary>Maximum size of a single entry (text, HTML or image) in bytes.</summary>
    public long MaxEntryBytes { get; init; } = 10 * 1024 * 1024;

    /// <summary>
    /// TCP port of the history UI (loopback only). Null: not configured, the host picks
    /// <see cref="DefaultUiPort"/> or any free port. A configured port is used strictly.
    /// </summary>
    public int? UiPort { get; init; }

    public static AppConfig Load() => Load(AppPaths.ConfigPath, Environment.GetEnvironmentVariable);

    internal static AppConfig Load(string configPath, Func<string, string?> getEnvironmentVariable)
    {
        var config = new AppConfig();

        if (File.Exists(configPath))
        {
            try
            {
                using var stream = File.OpenRead(configPath);
                config = JsonSerializer.Deserialize(stream, AppJsonContext.Default.AppConfig) ?? config;
            }
            catch (JsonException ex)
            {
                Console.Error.WriteLine($"clipmcp: ignoring invalid config file '{configPath}': {ex.Message}");
            }
        }

        return config with
        {
            MaxEntries = ReadInt(getEnvironmentVariable, "CLIPMCP_MAX_ENTRIES") ?? config.MaxEntries,
            MaxEntryBytes = ReadInt(getEnvironmentVariable, "CLIPMCP_MAX_ENTRY_BYTES") ?? config.MaxEntryBytes,
            UiPort = ReadInt(getEnvironmentVariable, "CLIPMCP_UI_PORT") ?? config.UiPort,
        };
    }

    private static int? ReadInt(Func<string, string?> getEnvironmentVariable, string name) =>
        int.TryParse(getEnvironmentVariable(name), out var value) && value > 0 ? value : null;
}
