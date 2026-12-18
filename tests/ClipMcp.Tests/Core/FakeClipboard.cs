using ClipMcp.Clipboard;

namespace ClipMcp.Tests.Core;

internal sealed class FakeClipboard : IClipboard
{
    public List<ClipboardPayload> Calls { get; } = [];
    public bool Fail { get; set; }

    public Task SetAsync(ClipboardPayload payload, CancellationToken cancellationToken = default)
    {
        if (Fail)
        {
            throw new ClipboardException("fake failure");
        }

        Calls.Add(payload);
        return Task.CompletedTask;
    }
}
