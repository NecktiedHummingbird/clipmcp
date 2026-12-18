using System.Net;
using ClipMcp.Ui;

namespace ClipMcp.Tests.Ui;

public sealed class LoopbackAddressTests
{
    [Fact]
    public void Browser_url_prefers_ipv6_when_usable()
    {
        Assert.Equal("http://[::1]:47821/", LoopbackAddress.GetBrowserUrl(useIPv6: true, 47821).AbsoluteUri);
        Assert.Equal("http://127.0.0.1:47821/", LoopbackAddress.GetBrowserUrl(useIPv6: false, 47821).AbsoluteUri);
    }

    [Fact]
    public void Ipv4_loopback_is_always_bound()
    {
        Assert.Equal([IPAddress.IPv6Loopback, IPAddress.Loopback], LoopbackAddress.GetListenAddresses(useIPv6: true));
        Assert.Equal([IPAddress.Loopback], LoopbackAddress.GetListenAddresses(useIPv6: false));
    }

    [Fact]
    public void Preferred_port_is_used_when_free()
    {
        var free = FreePort();

        Assert.Equal(free, LoopbackAddress.FindFreePort(free, useIPv6: false));
    }

    [Fact]
    public void Another_port_is_chosen_when_the_preferred_one_is_taken()
    {
        var blocker = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        blocker.Start();
        try
        {
            var taken = ((IPEndPoint)blocker.LocalEndpoint).Port;

            var port = LoopbackAddress.FindFreePort(taken, useIPv6: false);

            Assert.NotEqual(taken, port);
            Assert.InRange(port, 1, 65535);
        }
        finally
        {
            blocker.Stop();
        }
    }

    private static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
