using ClipMcp.Model;

namespace ClipMcp.Mcp;

public sealed record CopyResult(long Id, string Title, ClipKind Kind, long SizeBytes, string Message);

public sealed record HistoryResult(IReadOnlyList<ClipSummary> Entries, int Count);
