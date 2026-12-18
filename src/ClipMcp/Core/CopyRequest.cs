namespace ClipMcp.Core;

/// <summary>A request to put content on the clipboard and record it in the history.</summary>
public sealed record CopyRequest
{
    public string? Text { get; init; }
    public string? Html { get; init; }
    public string? ImagePath { get; init; }
    public string? ImageBase64 { get; init; }
    public string? Title { get; init; }
    public string? Agent { get; init; }
    public string? Session { get; init; }

    /// <summary>Readable name of the session given by the agent (kept for later copies).</summary>
    public string? SessionName { get; init; }
    public string? WorkingDirectory { get; init; }
}

/// <summary>The request cannot be fulfilled as given (shown to the caller as-is).</summary>
public sealed class InvalidCopyRequestException(string message) : Exception(message);
