namespace ClipMcp.Model;

/// <summary>A stored history entry. Image bytes are loaded separately (see HistoryStore.GetImage).</summary>
public sealed record ClipEntry
{
    public required long Id { get; init; }
    public required string Title { get; init; }
    public required ClipKind Kind { get; init; }
    public string? Text { get; init; }
    public string? Html { get; init; }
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
