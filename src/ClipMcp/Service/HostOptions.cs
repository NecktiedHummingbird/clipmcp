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

    public Uri UiUrl => Ui.LoopbackAddress.GetBrowserUrl(UseIPv6, Port);
}
