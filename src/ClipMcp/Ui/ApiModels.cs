using ClipMcp.Model;

namespace ClipMcp.Ui;

/// <summary>Describes the running host; returned by the UI API and the IPC API.</summary>
public sealed record InfoResponse(string Name, string Version, string DataDirectory, string UiUrl, int ProcessId);

public sealed record EntriesResponse(IReadOnlyList<ClipSummary> Entries, long? NextCursor);

public sealed record FacetsResponse(IReadOnlyList<string> Agents, IReadOnlyList<string> Sessions);

public sealed record PinRequest(bool Pinned);

public sealed record ErrorResponse(string Error);

public sealed record DeleteAllResponse(int Deleted);
