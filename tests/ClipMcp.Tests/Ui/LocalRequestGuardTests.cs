using ClipMcp.Ui;

namespace ClipMcp.Tests.Ui;

public sealed class LocalRequestGuardTests
{
    [Theory]
    [InlineData("GET", "127.0.0.1", null, true)]
    [InlineData("GET", "[::1]", null, true)]
    [InlineData("GET", "localhost", "http://localhost:47821", true)]
    [InlineData("GET", "evil.example", null, false)]                         // DNS rebinding
    [InlineData("GET", "127.0.0.1", "https://evil.example", false)]
    [InlineData("POST", "127.0.0.1", "http://127.0.0.1:47821", true)]
    [InlineData("POST", "[::1]", "http://[::1]:47821", true)]
    [InlineData("POST", "127.0.0.1", null, false)]                          // changing request without Origin
    [InlineData("DELETE", "127.0.0.1", "http://127.0.0.1:1234", false)]     // other local port
    [InlineData("DELETE", "127.0.0.1", "https://evil.example", false)]
    public void Checks_host_and_origin(string method, string host, string? origin, bool expected) =>
        Assert.Equal(expected, LocalRequestGuard.IsAllowed(method, host, origin, port: 47821));
}
