using System.Net;
using System.Net.Sockets;

namespace ClipMcp.Ui;

/// <summary>
/// The UI only listens on the loopback interface. IPv6 (::1) is preferred when the
/// machine supports it; 127.0.0.1 is always bound as well.
/// </summary>
public static class LoopbackAddress
{
    /// <summary>True if the OS supports IPv6 and a socket can actually be bound to ::1.</summary>
    public static bool IsIPv6Usable()
    {
        if (!Socket.OSSupportsIPv6)
        {
            return false;
        }

        try
        {
            // Port 0: we only test the capability, not whether our port is free.
            var listener = new TcpListener(IPAddress.IPv6Loopback, 0);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public static IReadOnlyList<IPAddress> GetListenAddresses(bool useIPv6) =>
        useIPv6 ? [IPAddress.IPv6Loopback, IPAddress.Loopback] : [IPAddress.Loopback];

    /// <summary>The address the browser is sent to: http://[::1]:port/ or http://127.0.0.1:port/.</summary>
    public static Uri GetBrowserUrl(bool useIPv6, int port) =>
        new(useIPv6 ? $"http://[::1]:{port}/" : $"http://127.0.0.1:{port}/");
}
