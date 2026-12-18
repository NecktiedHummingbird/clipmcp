namespace ClipMcp.Clipboard;

/// <summary>Writes to the system clipboard of the current platform.</summary>
public interface IClipboard
{
    /// <exception cref="ClipboardException">The clipboard could not be set.</exception>
    Task SetAsync(ClipboardPayload payload, CancellationToken cancellationToken = default);
}

public sealed class ClipboardException(string message, Exception? inner = null) : Exception(message, inner);
