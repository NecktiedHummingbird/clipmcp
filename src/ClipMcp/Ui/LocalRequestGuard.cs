namespace ClipMcp.Ui;

/// <summary>
/// Protects the local UI against other websites in the same browser:
/// <list type="bullet">
///   <item>DNS rebinding: requests must be addressed to a loopback host name.</item>
///   <item>Cross-site requests: changing requests (POST, DELETE …) must carry an Origin of this UI.</item>
/// </list>
/// </summary>
public static class LocalRequestGuard
{
    private static readonly HashSet<string> LoopbackHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost", "127.0.0.1", "[::1]",
    };

    public static bool IsAllowedHost(string? host) => host is not null && LoopbackHosts.Contains(host);

    public static bool IsAllowedOrigin(string? origin, int port) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttp
        && uri.Port == port
        && IsAllowedHost(uri.Host);

    public static bool IsAllowed(string method, string? host, string? origin, int port)
    {
        if (!IsAllowedHost(host))
        {
            return false;
        }

        var isSafeMethod = method is "GET" or "HEAD";
        return isSafeMethod ? origin is null || IsAllowedOrigin(origin, port) : IsAllowedOrigin(origin, port);
    }
}
