using ClipMcp.Model;

namespace ClipMcp.Ui;

/// <summary>Describes the running host; returned by the UI API and the IPC API.</summary>
public sealed record InfoResponse(string Name, string Version, string DataDirectory, string UiUrl, int ProcessId);

public sealed record EntriesResponse(IReadOnlyList<ClipSummary> Entries, long? NextCursor);

public sealed record FacetsResponse(IReadOnlyList<string> Agents, IReadOnlyList<SessionInfo> Sessions);

/// <summary>Names a session; an empty name removes the user's name again.</summary>
public sealed record RenameSessionRequest(string Session, string? Name);

public sealed record PinRequest(bool Pinned);

public sealed record ErrorResponse(string Error);

public sealed record DeleteAllResponse(int Deleted);

/// <summary>Entries selected in the UI to delete at once.</summary>
public sealed record DeleteEntriesRequest(IReadOnlyList<long> Ids);

/// <summary>Entries selected in the UI to pin or unpin at once.</summary>
public sealed record PinEntriesRequest(IReadOnlyList<long> Ids, bool Pinned);

/// <summary>How many of the requested entries were found and changed.</summary>
public sealed record ChangedResponse(int Changed);

/// <summary>The settings page: effective values plus what the page needs to explain them.</summary>
/// <param name="UiPort">Configured port; null = automatic.</param>
/// <param name="CurrentPort">The port the UI runs on right now.</param>
/// <param name="Language">Configured language; null = automatic (browser / operating system).</param>
/// <param name="SetByEnvironment">Settings fixed by an environment variable (read-only in the UI).</param>
/// <param name="RestartRequired">A changed setting (the port) takes effect after restarting the host.</param>
public sealed record SettingsResponse(
    int MaxEntries,
    long MaxEntryBytes,
    int? UiPort,
    int CurrentPort,
    string? Language,
    bool Autostart,
    IReadOnlyList<string> SetByEnvironment,
    string ConfigPath,
    bool RestartRequired,
    int EmptySessionDays,
    bool Notifications,
    bool NotificationsAvailable);

/// <param name="EmptySessionDays">Days until a session without entries is forgotten; 0 = right away, -1 = never.</param>
public sealed record SettingsRequest(
    int MaxEntries, long MaxEntryBytes, int? UiPort, string? Language, bool Autostart,
    int EmptySessionDays = Configuration.AppConfig.DefaultEmptySessionDays,
    bool Notifications = true);
