namespace ClipMcp.Model;

/// <summary>Filter for listing the history. All criteria are optional and combined with AND.</summary>
public sealed record HistoryQuery
{
    /// <summary>Full-text search over title and content (prefix match per word).</summary>
    public string? Search { get; init; }

    public string? Agent { get; init; }
    public string? Session { get; init; }
    public ClipKind? Kind { get; init; }
    public bool PinnedOnly { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }

    /// <summary>Paging cursor: only entries with an id lower than this.</summary>
    public long? BeforeId { get; init; }

    public int Limit { get; init; } = 50;
}
