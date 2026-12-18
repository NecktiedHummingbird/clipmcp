using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace ClipMcp.Clipboard.Wayland;

/// <summary>
/// Sets the Wayland clipboard through the data-control protocol (ext-data-control-v1,
/// or the older wlr variant), which lets a client without a window own the selection.
/// </summary>
/// <remarks>
/// Wayland has no clipboard storage: the owner sends the data on request, every time an
/// application pastes. This object must therefore live as long as the content should stay
/// available (in clipmcp: the host process). When another application copies, the
/// compositor cancels our source and we release it.
/// </remarks>
[SupportedOSPlatform("linux")]
public sealed class DataControlClipboard : IClipboard, IDisposable
{
    // ext-data-control-v1 first; zwlr-data-control-unstable-v1 has the same requests and events.
    private static readonly string[] ManagerInterfaces = ["ext_data_control_manager_v1", "zwlr_data_control_manager_v1"];
    private const string SeatInterface = "wl_seat";

    private const ushort RegistryBind = 0;
    private const ushort RegistryEventGlobal = 0;
    private const ushort ManagerCreateDataSource = 0;
    private const ushort ManagerGetDataDevice = 1;
    private const ushort DeviceSetSelection = 0;
    private const ushort DeviceEventDataOffer = 0;
    private const ushort DeviceEventFinished = 2;
    private const ushort SourceOffer = 0;
    private const ushort SourceDestroy = 1;
    private const ushort SourceEventSend = 0;
    private const ushort SourceEventCancelled = 1;
    private const ushort OfferDestroy = 1;

    private readonly WaylandConnection _connection;
    private readonly uint _managerId;
    private readonly uint _deviceId;
    private readonly Lock _lock = new();
    private readonly Dictionary<uint, IReadOnlyList<KeyValuePair<string, byte[]>>> _sources = [];
    private bool _deviceFinished;

    private DataControlClipboard(WaylandConnection connection, uint managerId, uint deviceId, string protocol)
    {
        _connection = connection;
        _managerId = managerId;
        _deviceId = deviceId;
        Protocol = protocol;
    }

    /// <summary>The protocol in use, e.g. "ext_data_control_manager_v1".</summary>
    public string Protocol { get; }

    /// <summary>False when the connection broke (e.g. compositor restart); create a new instance then.</summary>
    public bool IsUsable
    {
        get
        {
            lock (_lock)
            {
                return _connection.IsAlive && !_deviceFinished;
            }
        }
    }

    /// <summary>Why the clipboard is no longer usable, for diagnostics.</summary>
    public string? FailureReason
    {
        get
        {
            lock (_lock)
            {
                return _connection.Fault?.Message ?? (_deviceFinished ? "The compositor ended the data-control device." : null);
            }
        }
    }

    /// <summary>Connects to the compositor. Returns null if it does not offer data-control.</summary>
    public static async Task<DataControlClipboard?> TryConnectAsync(string socketPath, CancellationToken cancellationToken = default)
    {
        var connection = WaylandConnection.Connect(socketPath);
        try
        {
            var globals = new List<(uint Name, string Interface, uint Version)>();
            var registryId = connection.GetRegistry(message =>
            {
                if (message.Opcode == RegistryEventGlobal)
                {
                    var arguments = message.Arguments();
                    var global = (arguments.UInt(), arguments.String() ?? string.Empty, arguments.UInt());
                    lock (globals)
                    {
                        globals.Add(global);
                    }
                }
            });
            await connection.RoundtripAsync(cancellationToken);

            (uint Name, string Interface, uint Version)? manager, seat;
            lock (globals)
            {
                manager = ManagerInterfaces
                    .Select(name => globals.FirstOrDefault(g => g.Interface == name))
                    .FirstOrDefault(g => g.Interface is not null);
                seat = globals.FirstOrDefault(g => g.Interface == SeatInterface);
            }

            if (manager?.Interface is null || seat?.Interface is null)
            {
                connection.Dispose();
                return null;
            }

            var managerId = Bind(connection, registryId, manager.Value);
            var seatId = Bind(connection, registryId, seat.Value);

            var deviceId = connection.NewId();
            var clipboard = new DataControlClipboard(connection, managerId, deviceId, manager.Value.Interface);
            connection.Register(deviceId, clipboard.OnDeviceEvent);
            connection.Send(new WaylandMessageBuilder(managerId, ManagerGetDataDevice).Object(deviceId).Object(seatId));

            await connection.RoundtripAsync(cancellationToken);
            return clipboard;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public async Task SetAsync(ClipboardPayload payload, CancellationToken cancellationToken = default)
    {
        var offers = ClipboardMimeTypes.For(payload);
        var sourceId = _connection.NewId();

        lock (_lock)
        {
            _sources[sourceId] = offers;
        }

        _connection.Register(sourceId, message => OnSourceEvent(sourceId, message));
        _connection.Send(new WaylandMessageBuilder(_managerId, ManagerCreateDataSource).Object(sourceId));
        foreach (var (mimeType, _) in offers)
        {
            _connection.Send(new WaylandMessageBuilder(sourceId, SourceOffer).String(mimeType));
        }

        _connection.Send(new WaylandMessageBuilder(_deviceId, DeviceSetSelection).Object(sourceId));

        // Makes protocol errors surface here instead of being lost.
        await _connection.RoundtripAsync(cancellationToken);
    }

    public void Dispose() => _connection.Dispose();

    private static uint Bind(WaylandConnection connection, uint registryId, (uint Name, string Interface, uint Version) global)
    {
        var id = connection.NewId();
        connection.Send(new WaylandMessageBuilder(registryId, RegistryBind)
            .UInt(global.Name)
            .String(global.Interface)
            .UInt(1) // version 1 has everything we need
            .Object(id));
        return id;
    }

    private void OnDeviceEvent(WaylandEvent message)
    {
        switch (message.Opcode)
        {
            case DeviceEventDataOffer:
                // We never read the clipboard, so every offer the compositor announces is released right away.
                var offerId = message.Arguments().UInt();
                TrySend(new WaylandMessageBuilder(offerId, OfferDestroy));
                break;

            case DeviceEventFinished:
                lock (_lock)
                {
                    _deviceFinished = true;
                }

                break;
        }
    }

    private void OnSourceEvent(uint sourceId, WaylandEvent message)
    {
        switch (message.Opcode)
        {
            case SourceEventSend:
                // An application pastes: write the requested format into the pipe it gave us.
                var mimeType = message.Arguments().String();
                var fd = _connection.TakeFileDescriptor();
                byte[]? data;
                lock (_lock)
                {
                    data = _sources.TryGetValue(sourceId, out var offers)
                        ? offers.FirstOrDefault(offer => offer.Key == mimeType).Value
                        : null;
                }

                // Write off the reader thread: large images must not block event handling.
                _ = Task.Run(() => WriteAndClose(fd, data));
                break;

            case SourceEventCancelled:
                // Someone else owns the clipboard now. Some compositors (KWin) send "cancelled"
                // more than once; destroying twice would be a protocol error, so only the first counts.
                bool released;
                lock (_lock)
                {
                    released = _sources.Remove(sourceId);
                }

                if (released)
                {
                    TrySend(new WaylandMessageBuilder(sourceId, SourceDestroy));
                }

                break;
        }
    }

    private void TrySend(WaylandMessageBuilder message)
    {
        try
        {
            _connection.Send(message);
        }
        catch (Exception ex) when (ex is ClipboardException or System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            // Connection is gone; IsUsable reports it.
        }
    }

    private static void WriteAndClose(int fd, byte[]? data)
    {
        using var handle = new SafeFileHandle(fd, ownsHandle: true);
        if (data is null)
        {
            return;
        }

        try
        {
            using var pipe = new FileStream(handle, FileAccess.Write, bufferSize: 0);
            pipe.Write(data);
        }
        catch (IOException)
        {
            // The reading application went away (EPIPE); nothing to do.
        }
    }
}
