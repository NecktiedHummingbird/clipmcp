namespace ClipMcp.Clipboard;

/// <summary>
/// What to put on the system clipboard. Exactly one of these combinations is used:
/// <list type="bullet">
///   <item><see cref="Png"/>: an image</item>
///   <item><see cref="Html"/> with optional <see cref="Text"/> as plain-text fallback</item>
///   <item><see cref="Text"/> only</item>
/// </list>
/// </summary>
public sealed record ClipboardPayload(string? Text = null, string? Html = null, byte[]? Png = null);
