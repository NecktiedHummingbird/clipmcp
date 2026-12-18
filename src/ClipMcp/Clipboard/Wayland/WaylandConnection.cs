using System.Net.Sockets;
using System.Runtime.Versioning;

namespace ClipMcp.Clipboard.Wayland;

/// <summary>
/// A minimal Wayland client connection: sends requests, reads events on a background
/// thread and dispatches them to handlers registered per object id.
/// </summary>
/// <remarks>
/// Object ids are allocated by us and never reused (2^32 is plenty). A handler stays
/// registered until the compositor confirms the object's destruction with
/// <c>wl_display.delete_id</c>, so late events (and their file descriptors) are still consumed.
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class WaylandConnection : IDisposable
{
    public const uint DisplayId = 1;

    private const ushort DisplaySync = 0;
    private const ushort DisplayGetRegistry = 1;
    private const ushort DisplayEventError = 0;
    private const ushort DisplayEventDeleteId = 1;
    private const ushort CallbackEventDone = 0;

    private static readonly TimeSpan RoundtripTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Set CLIPMCP_WAYLAND_DEBUG=1 to trace every message on stderr.</summary>
    private static readonly bool Trace = Environment.GetEnvironmentVariable("CLIPMCP_WAYLAND_DEBUG") == "1";

    private readonly Socket _socket;
    private readonly Lock _sendLock = new();
    private readonly Lock _stateLock = new();
    private readonly Dictionary<uint, Action<WaylandEvent>> _handlers = [];
    private readonly Queue<int> _receivedFds = new();
    private readonly List<TaskCompletionSource> _pendingRoundtrips = [];
    private readonly Thread _readerThread;
    private uint _nextId = DisplayId + 1;
    private Exception? _fault;

    private WaylandConnection(Socket socket)
    {
        _socket = socket;
        _readerThread = new Thread(ReadLoop) { IsBackground = true, Name = "wayland-reader" };
        _readerThread.Start();
    }

    /// <summary>False after the compositor reported an error or closed the connection.</summary>
    public bool IsAlive
    {
        get
        {
            lock (_stateLock)
            {
                return _fault is null;
            }
        }
    }

    public static WaylandConnection Connect(string socketPath)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(socketPath));
            socket.Blocking = true; // the reader thread uses blocking recvmsg on the same descriptor
            return new WaylandConnection(socket);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Why the connection stopped working, or null while it is alive.</summary>
    public Exception? Fault
    {
        get
        {
            lock (_stateLock)
            {
                return _fault;
            }
        }
    }

    public uint NewId()
    {
        lock (_stateLock)
        {
            return _nextId++;
        }
    }

    /// <summary>Handles events for <paramref name="objectId"/> until the compositor deletes the object.</summary>
    public void Register(uint objectId, Action<WaylandEvent> handler)
    {
        lock (_stateLock)
        {
            _handlers[objectId] = handler;
        }
    }

    public void Send(byte[] message)
    {
        ThrowIfFaulted();
        if (Trace)
        {
            Console.Error.WriteLine($"wayland -> {BitConverter.ToUInt32(message, 0)}.{BitConverter.ToUInt16(message, 4)} ({message.Length} bytes)");
        }

        lock (_sendLock)
        {
            _socket.Send(message);
        }
    }

    public void Send(WaylandMessageBuilder message) => Send(message.Build());

    /// <summary>Takes the next file descriptor that came with an event (in arrival order).</summary>
    public int TakeFileDescriptor()
    {
        lock (_stateLock)
        {
            return _receivedFds.Count > 0
                ? _receivedFds.Dequeue()
                : throw new InvalidDataException("Expected a file descriptor, but none was received.");
        }
    }

    /// <summary>Creates the registry; its events list the globals the compositor offers.</summary>
    public uint GetRegistry(Action<WaylandEvent> handler)
    {
        var registryId = NewId();
        Register(registryId, handler);
        Send(new WaylandMessageBuilder(DisplayId, DisplayGetRegistry).Object(registryId));
        return registryId;
    }

    /// <summary>
    /// Waits until the compositor has processed every request sent so far
    /// (wl_display.sync). Fails if the compositor reported a protocol error.
    /// </summary>
    public async Task RoundtripAsync(CancellationToken cancellationToken = default)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var callbackId = NewId();

        lock (_stateLock)
        {
            if (_fault is not null)
            {
                throw new ClipboardException("The Wayland connection is closed.", _fault);
            }

            _pendingRoundtrips.Add(done);
        }

        Register(callbackId, message =>
        {
            if (message.Opcode == CallbackEventDone)
            {
                done.TrySetResult();
            }
        });

        try
        {
            Send(new WaylandMessageBuilder(DisplayId, DisplaySync).Object(callbackId));
            await done.Task.WaitAsync(RoundtripTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            throw new ClipboardException("The Wayland compositor did not answer in time.");
        }
        finally
        {
            lock (_stateLock)
            {
                _pendingRoundtrips.Remove(done);
            }
        }
    }

    public void Dispose()
    {
        try
        {
            _socket.Shutdown(SocketShutdown.Both); // ends the blocking recvmsg in the reader thread
        }
        catch (SocketException)
        {
            // already closed
        }

        _readerThread.Join(TimeSpan.FromSeconds(2));
        _socket.Dispose();

        lock (_stateLock)
        {
            while (_receivedFds.TryDequeue(out var fd))
            {
                UnixSocketNative.close(fd);
            }
        }
    }

    private void ReadLoop()
    {
        var framer = new WaylandFramer();
        var buffer = new byte[4096];
        var fds = new List<int>();

        try
        {
            while (true)
            {
                fds.Clear();
                var received = UnixSocketNative.Receive(_socket.Handle, buffer, fds);
                if (received == 0)
                {
                    Fail(new IOException("The Wayland compositor closed the connection."));
                    return;
                }

                lock (_stateLock)
                {
                    fds.ForEach(_receivedFds.Enqueue);
                }

                framer.Append(buffer.AsSpan(0, received));
                while (framer.TryRead(out var message))
                {
                    Dispatch(message);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ObjectDisposedException or SocketException)
        {
            Fail(ex);
        }
    }

    private void Dispatch(WaylandEvent message)
    {
        if (Trace)
        {
            Console.Error.WriteLine($"wayland <- {message.ObjectId}.{message.Opcode} ({message.Body.Length} bytes)");
        }

        if (message.ObjectId == DisplayId)
        {
            HandleDisplayEvent(message);
            return;
        }

        Action<WaylandEvent>? handler;
        lock (_stateLock)
        {
            _handlers.TryGetValue(message.ObjectId, out handler);
        }

        // Events for objects we never registered (e.g. offers we destroyed) carry no fds and are ignored.
        handler?.Invoke(message);
    }

    private void HandleDisplayEvent(WaylandEvent message)
    {
        var arguments = message.Arguments();
        switch (message.Opcode)
        {
            case DisplayEventError:
                var objectId = arguments.UInt();
                var code = arguments.UInt();
                var text = arguments.String();
                Fail(new ClipboardException($"Wayland protocol error on object {objectId} (code {code}): {text}"));
                break;

            case DisplayEventDeleteId:
                var deletedId = arguments.UInt();
                lock (_stateLock)
                {
                    _handlers.Remove(deletedId);
                }

                break;
        }
    }

    private void Fail(Exception exception)
    {
        List<TaskCompletionSource> pending;
        lock (_stateLock)
        {
            _fault ??= exception;
            pending = [.. _pendingRoundtrips];
        }

        foreach (var roundtrip in pending)
        {
            roundtrip.TrySetException(new ClipboardException("The Wayland connection failed: " + exception.Message, exception));
        }
    }

    private void ThrowIfFaulted()
    {
        lock (_stateLock)
        {
            if (_fault is not null)
            {
                throw new ClipboardException("The Wayland connection is closed.", _fault);
            }
        }
    }
}
