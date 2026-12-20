using ClipMcp.Clipboard;
using ClipMcp.Configuration;
using ClipMcp.Core;
using ClipMcp.Storage;
using ClipMcp.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClipMcp.Service;

/// <summary>
/// The host: one long-running process that owns the clipboard, writes the history and
/// serves two separate interfaces:
/// <list type="bullet">
///   <item>the history UI and its API over HTTP on the loopback interface (for the browser),</item>
///   <item>the IPC API under /ipc on a Unix domain socket (for the MCP satellites).</item>
/// </list>
/// Each interface is only reachable through its own listener.
/// </summary>
public static class HostApp
{
    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; connect-src 'self'; frame-src 'self'; base-uri 'none'; form-action 'none'";

    public static WebApplication Build(HostOptions options, IClipboard clipboard, IAutostartSwitch? autostart = null)
    {
        var store = new HistoryStore(options.DatabasePath, options.MaxEntries)
        {
            EmptySessionRetention = AppConfig.EmptySessionRetention(options.EmptySessionDays),
        };
        store.Compact();
        var service = new ClipService(store, clipboard, options.MaxEntryBytes);
        var settings = new SettingsService(options, service, autostart ?? new SystemAutostartSwitch(), Environment.GetEnvironmentVariable);

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            foreach (var address in LoopbackAddress.GetListenAddresses(options.UseIPv6))
            {
                kestrel.Listen(address, options.Port);
            }

            kestrel.ListenUnixSocket(options.SocketPath);
        });

        builder.Services.ConfigureHttpJsonOptions(json =>
            json.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));
        builder.Services
            .AddSingleton(options)
            .AddSingleton(store)
            .AddSingleton(clipboard)
            .AddSingleton(service)
            .AddSingleton(settings)
            .AddSingleton<ChangeNotifier>()
            .AddHostedService(services => services.GetRequiredService<ChangeNotifier>())
            .AddHostedService<EmptySessionSweeper>();

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            // Connections over the Unix socket have no IP address; TCP connections always have one.
            var viaSocket = context.Connection.LocalIpAddress is null;
            var isIpc = context.Request.Path.StartsWithSegments(IpcEndpoints.Prefix);

            // IPC only through the socket; browser traffic only through TCP and only from our own page.
            if (viaSocket != isIpc || (!viaSocket && !IsAllowedBrowserRequest(context.Request, context.Connection.LocalPort)))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            if (!viaSocket)
            {
                var headers = context.Response.Headers;
                headers.ContentSecurityPolicy = ContentSecurityPolicy;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "no-referrer";
                headers.CacheControl = "no-store";
            }

            await next(context);
        });

        UiEndpoints.Map(app);
        IpcEndpoints.Map(app);

        // The socket file stays behind otherwise.
        app.Lifetime.ApplicationStopped.Register(() => TryDelete(options.SocketPath));
        return app;
    }

    /// <summary>Removes a socket left over by a crashed host (the caller holds the host lock).</summary>
    public static void PrepareSocket(string socketPath)
    {
        TryDelete(socketPath);
        Directory.CreateDirectory(Path.GetDirectoryName(socketPath)!);
    }

    /// <summary>Restricts the socket to the current user (the directory is already private; this is a second fence).</summary>
    public static void RestrictSocketPermissions(string socketPath)
    {
        if (!OperatingSystem.IsWindows() && File.Exists(socketPath))
        {
            File.SetUnixFileMode(socketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <param name="port">The port the request came in on: the page's own origin must name it.</param>
    private static bool IsAllowedBrowserRequest(HttpRequest request, int port)
    {
        var origin = request.Headers.Origin.Count > 0 ? request.Headers.Origin.ToString() : null;
        return LocalRequestGuard.IsAllowed(request.Method, request.Host.Host, origin, port);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
