namespace ClipMcp.Service;

/// <summary>Everything the host needs to start; built from config and command line (or by tests).</summary>
public sealed record HostOptions
{
    public required string DatabasePath { get; init; }
    public required string SocketPath { get; init; }
    public required int Port { get; init; }
    public required bool UseIPv6 { get; init; }
    public int MaxEntries { get; init; } = 500;
    public long MaxEntryBytes { get; init; } = 10 * 1024 * 1024;
    public int EmptySessionDays { get; init; } = Configuration.AppConfig.DefaultEmptySessionDays;

    /// <summary>The config file the settings page edits.</summary>
    public string ConfigPath { get; init; } = Configuration.AppPaths.ConfigPath;

    public Uri UiUrl => Ui.LoopbackAddress.GetBrowserUrl(UseIPv6, Port);
}
