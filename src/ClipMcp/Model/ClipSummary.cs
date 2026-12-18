namespace ClipMcp.Model;

/// <summary>Compact list item: no full content, only a short preview.</summary>
public sealed record ClipSummary
{
    public required long Id { get; init; }
    public required string Title { get; init; }
    public required ClipKind Kind { get; init; }
    public required string Preview { get; init; }
    public int? ImageWidth { get; init; }
    public int? ImageHeight { get; init; }
    public required long SizeBytes { get; init; }
    public string? Agent { get; init; }
    public string? Session { get; init; }

    /// <summary>Readable name of the session (user's, agent's or automatic).</summary>
    public string? SessionName { get; init; }
    public string? WorkingDirectory { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    /// <summary>When the entry was last put on the clipboard: its creation, or the latest restore.</summary>
    public required DateTimeOffset LastUsedAt { get; init; }
    public required bool Pinned { get; init; }
}
