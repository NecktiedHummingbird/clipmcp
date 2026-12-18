using System.Runtime.Versioning;
using ClipMcp.Clipboard.Wayland;

namespace ClipMcp.Clipboard;

/// <summary>
/// Linux clipboard: our own Wayland data-control client, no external tools needed.
/// Compositors without data-control (e.g. GNOME) fall back to <c>wl-copy</c>.
/// Only Wayland sessions are supported.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxClipboard : IClipboard, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly WlCopyClipboard _wlCopy = new();
    private DataControlClipboard? _dataControl;
    private bool _dataControlUnsupported;

    public async Task SetAsync(ClipboardPayload payload, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var dataControl = await GetDataControlAsync(cancellationToken);
            if (dataControl is not null)
            {
                await dataControl.SetAsync(payload, cancellationToken);
            }
            else
            {
                await _wlCopy.SetAsync(payload, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _dataControl?.Dispose();
        _gate.Dispose();
    }

    private async Task<DataControlClipboard?> GetDataControlAsync(CancellationToken cancellationToken)
    {
        if (_dataControl is { IsUsable: true })
        {
            return _dataControl;
        }

        // Reconnect after the compositor restarted (or the first time).
        _dataControl?.Dispose();
        _dataControl = null;
        if (_dataControlUnsupported)
        {
            return null;
        }

        var socketPath = WaylandSocketPath.Resolve(Environment.GetEnvironmentVariable)
            ?? throw new ClipboardException("No Wayland session found (WAYLAND_DISPLAY is not set). Only Wayland is supported on Linux.");

        try
        {
            _dataControl = await DataControlClipboard.TryConnectAsync(socketPath, cancellationToken);
        }
        catch (System.Net.Sockets.SocketException ex)
        {
            throw new ClipboardException($"Could not connect to the Wayland compositor at {socketPath}: {ex.Message}", ex);
        }

        _dataControlUnsupported = _dataControl is null;
        return _dataControl;
    }
}
