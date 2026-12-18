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

    /// <summary>
    /// Returns <paramref name="preferredPort"/> if it is free on all listen addresses,
    /// otherwise a free port chosen by the OS. The same port is used for IPv6 and IPv4,
    /// so http://[::1]:port and http://127.0.0.1:port both work.
    /// </summary>
    public static int FindFreePort(int preferredPort, bool useIPv6)
    {
        var addresses = GetListenAddresses(useIPv6);
        if (IsPortFree(preferredPort, useIPv6))
        {
            return preferredPort;
        }

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var candidate = ReserveAnyPort(addresses[0]);
            if (IsFree(candidate, addresses))
            {
                return candidate;
            }
        }

        throw new IOException("Could not find a free port on the loopback interface.");
    }

    public static IReadOnlyList<IPAddress> GetListenAddresses(bool useIPv6) =>
        useIPv6 ? [IPAddress.IPv6Loopback, IPAddress.Loopback] : [IPAddress.Loopback];

    /// <summary>True if <paramref name="port"/> can be bound on every listen address.</summary>
    public static bool IsPortFree(int port, bool useIPv6) => IsFree(port, GetListenAddresses(useIPv6));

    private static bool IsFree(int port, IReadOnlyList<IPAddress> addresses)
    {
        var listeners = new List<TcpListener>();
        try
        {
            foreach (var address in addresses)
            {
                var listener = new TcpListener(address, port);
                if (address.AddressFamily == AddressFamily.InterNetworkV6)
                {
                    listener.Server.DualMode = false; // check ::1 on its own, 127.0.0.1 is checked separately
                }

                listener.Start();
                listeners.Add(listener);
            }

            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        finally
        {
            listeners.ForEach(listener => listener.Stop());
        }
    }

    private static int ReserveAnyPort(IPAddress address)
    {
        var listener = new TcpListener(address, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>The address the browser is sent to: http://[::1]:port/ or http://127.0.0.1:port/.</summary>
    public static Uri GetBrowserUrl(bool useIPv6, int port) =>
        new(useIPv6 ? $"http://[::1]:{port}/" : $"http://127.0.0.1:{port}/");
}
