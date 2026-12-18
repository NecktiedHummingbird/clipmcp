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
}
