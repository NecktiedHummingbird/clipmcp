using ClipMcp.Model;

namespace ClipMcp.Ui;

public sealed record InfoResponse(string Name, string Version, string DataDirectory);

public sealed record EntriesResponse(IReadOnlyList<ClipSummary> Entries, long? NextCursor);

public sealed record FacetsResponse(IReadOnlyList<string> Agents, IReadOnlyList<string> Sessions);

public sealed record PinRequest(bool Pinned);

public sealed record ErrorResponse(string Error);
