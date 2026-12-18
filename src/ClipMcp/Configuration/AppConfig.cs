using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ClipMcp.Configuration;

/// <summary>
/// User settings. Read from config.json in the data directory;
/// environment variables (CLIPMCP_*) take precedence over the file.
/// The history UI edits the file (see <see cref="Save"/>).
/// </summary>
public sealed record AppConfig
{
    /// <summary>Preferred UI port when none is configured; another free port is used if it is taken.</summary>
    public const int DefaultUiPort = 47821;

    /// <summary>Languages of the UI and the tray menu. The first one is the fallback.</summary>
    public static readonly IReadOnlyList<string> SupportedLanguages = ["en", "de"];

    /// <summary>Maximum number of unpinned history entries. Pinned entries are never pruned.</summary>
    public int MaxEntries { get; init; } = 500;

    /// <summary>Maximum size of a single entry (text, HTML or image) in bytes.</summary>
    public long MaxEntryBytes { get; init; } = 10 * 1024 * 1024;

    /// <summary>
    /// TCP port of the history UI (loopback only). Null: not configured, the host picks
    /// <see cref="DefaultUiPort"/> or any free port. A configured port is used strictly.
    /// </summary>
    public int? UiPort { get; init; }

    /// <summary>"en" or "de"; null follows the browser (UI) and the operating system (tray).</summary>
    public string? Language { get; init; }

    /// <summary>Environment variable for each setting, keyed by its JSON name.</summary>
    public static IReadOnlyDictionary<string, string> EnvironmentVariables { get; } = new Dictionary<string, string>
    {
        ["maxEntries"] = "CLIPMCP_MAX_ENTRIES",
        ["maxEntryBytes"] = "CLIPMCP_MAX_ENTRY_BYTES",
        ["uiPort"] = "CLIPMCP_UI_PORT",
        ["language"] = "CLIPMCP_LANGUAGE",
    };

    private static readonly Lazy<JsonTypeInfo<AppConfig>> IndentedTypeInfo = new(() =>
    {
        var options = new JsonSerializerOptions(AppJsonContext.Default.Options) { WriteIndented = true };
        return (JsonTypeInfo<AppConfig>)options.GetTypeInfo(typeof(AppConfig));
    });

    public static AppConfig Load() => Load(AppPaths.ConfigPath, Environment.GetEnvironmentVariable);

    internal static AppConfig Load(string configPath, Func<string, string?> getEnvironmentVariable) =>
        ApplyEnvironment(ReadFile(configPath), getEnvironmentVariable);

    /// <summary>The settings from the file alone (defaults if it is missing or invalid).</summary>
    public static AppConfig ReadFile(string configPath)
    {
        if (!File.Exists(configPath))
        {
            return new AppConfig();
        }

        try
        {
            using var stream = File.OpenRead(configPath);
            return JsonSerializer.Deserialize(stream, AppJsonContext.Default.AppConfig) ?? new AppConfig();
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"clipmcp: ignoring invalid config file '{configPath}': {ex.Message}");
            return new AppConfig();
        }
    }

    /// <summary>Writes the settings to the file (replacing it; comments in it are lost).</summary>
    public static void Save(string configPath, AppConfig config)
    {
        var temporary = configPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(config, IndentedTypeInfo.Value) + Environment.NewLine);
        File.Move(temporary, configPath, overwrite: true); // never leave a half-written file behind
    }

    public static AppConfig ApplyEnvironment(AppConfig config, Func<string, string?> getEnvironmentVariable) => config with
    {
        MaxEntries = ReadInt(getEnvironmentVariable, "CLIPMCP_MAX_ENTRIES") ?? config.MaxEntries,
        MaxEntryBytes = ReadInt(getEnvironmentVariable, "CLIPMCP_MAX_ENTRY_BYTES") ?? config.MaxEntryBytes,
        UiPort = ReadInt(getEnvironmentVariable, "CLIPMCP_UI_PORT") ?? config.UiPort,
        Language = ReadLanguage(getEnvironmentVariable) ?? config.Language,
    };

    /// <summary>JSON names of the settings an environment variable currently overrides.</summary>
    public static IReadOnlyList<string> OverriddenByEnvironment(Func<string, string?> getEnvironmentVariable) =>
        EnvironmentVariables
            .Where(pair => pair.Key == "language"
                ? ReadLanguage(getEnvironmentVariable) is not null
                : ReadInt(getEnvironmentVariable, pair.Value) is not null)
            .Select(pair => pair.Key)
            .ToList();

    /// <summary>"de-DE", "de_DE.UTF-8" or "DE" → "de"; null if not a supported language.</summary>
    public static string? NormalizeLanguage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var code = value.Trim().Split('-', '_', '.', '@')[0].ToLowerInvariant();
        return SupportedLanguages.Contains(code) ? code : null;
    }

    private static string? ReadLanguage(Func<string, string?> getEnvironmentVariable) =>
        NormalizeLanguage(getEnvironmentVariable("CLIPMCP_LANGUAGE"));

    private static int? ReadInt(Func<string, string?> getEnvironmentVariable, string name) =>
        int.TryParse(getEnvironmentVariable(name), out var value) && value > 0 ? value : null;
}
