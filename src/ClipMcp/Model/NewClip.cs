namespace ClipMcp.Model;

/// <summary>Everything needed to record a new clipboard entry.</summary>
public sealed record NewClip
{
    public required string Title { get; init; }
    public required ClipKind Kind { get; init; }

    /// <summary>Plain text. For <see cref="ClipKind.Html"/> this is the optional plain-text fallback.</summary>
    public string? Text { get; init; }

    public string? Html { get; init; }

    /// <summary>PNG bytes for <see cref="ClipKind.Image"/>.</summary>
    public byte[]? Png { get; init; }

    public int? ImageWidth { get; init; }
    public int? ImageHeight { get; init; }

    public string? Agent { get; init; }
    public string? Session { get; init; }

    /// <summary>Name of the session given by the agent, if any.</summary>
    public string? SessionName { get; init; }
    public string? WorkingDirectory { get; init; }

    public long SizeBytes =>
        (Text is null ? 0 : System.Text.Encoding.UTF8.GetByteCount(Text))
        + (Html is null ? 0 : System.Text.Encoding.UTF8.GetByteCount(Html))
        + (Png?.LongLength ?? 0);
}
