using ClipMcp.Clipboard;
using ClipMcp.Configuration;
using ClipMcp.Core;
using ClipMcp.Tray;
using ClipMcp.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClipMcp.Service;

/// <summary>
/// <c>clipmcp host</c>: runs the host in the foreground until it is stopped
/// (Ctrl+C, <c>clipmcp stop</c>, or later the tray menu).
/// </summary>
public static class HostCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        var config = AppConfig.Load();
        if (!TryParseArguments(args, config.UiPort, out var port, out var openBrowser, out var detached))
        {
            return 2;
        }

        AppPaths.EnsureDataDirectoryExists();
        if (detached)
        {
            HostLauncher.DetachCurrentProcess(AppPaths.LogPath);
        }

        using var hostLock = HostLock.TryAcquire(AppPaths.LockPath);
        if (hostLock is null)
        {
            using var client = new HostClient(AppPaths.SocketPath);
            var info = await client.TryGetInfoAsync();
            Console.WriteLine(info is null
                ? "Another clipmcp host is starting or running."
                : $"clipmcp host is already running (pid {info.ProcessId}): {info.UiUrl}");
            if (openBrowser && info is not null)
            {
                BrowserLauncher.TryOpen(new Uri(info.UiUrl));
            }

            return 0;
        }

        var options = new HostOptions
        {
            DatabasePath = AppPaths.DatabasePath,
            SocketPath = AppPaths.SocketPath,
            Port = port,
            UseIPv6 = LoopbackAddress.IsIPv6Usable(),
            MaxEntries = config.MaxEntries,
            MaxEntryBytes = config.MaxEntryBytes,
        };

        HostApp.PrepareSocket(options.SocketPath);
        var app = HostApp.Build(options, ClipboardFactory.Create());

        try
        {
            await app.StartAsync();
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"Could not start the host: {ex.Message}");
            Console.Error.WriteLine("If the port is taken, choose another one with --port or the uiPort setting.");
            return 1;
        }

        HostApp.RestrictSocketPermissions(options.SocketPath);
        Console.WriteLine($"[{DateTimeOffset.Now:u}] clipmcp host {AppInfo.Version} running (pid {Environment.ProcessId}).");
        Console.WriteLine($"History UI: {options.UiUrl}");
        if (openBrowser && !BrowserLauncher.TryOpen(options.UiUrl))
        {
            Console.WriteLine("Could not open a browser; open the address above manually.");
        }

        using var tray = TrayIconFactory.Create();
        var trayController = new TrayController(
            tray,
            app.Services.GetRequiredService<ClipService>(),
            app.Services.GetRequiredService<ChangeNotifier>(),
            openHistory: () => BrowserLauncher.TryOpen(options.UiUrl),
            quit: app.Lifetime.StopApplication);
        var trayTask = trayController.RunAsync(app.Lifetime.ApplicationStopping);

        await app.WaitForShutdownAsync();
        await trayTask;
        (app.Services.GetRequiredService<IClipboard>() as IDisposable)?.Dispose();
        Console.WriteLine($"[{DateTimeOffset.Now:u}] clipmcp host stopped.");
        return 0;
    }

    private static bool TryParseArguments(string[] args, int defaultPort, out int port, out bool openBrowser, out bool detached)
    {
        port = defaultPort;
        openBrowser = false;
        detached = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--open":
                    openBrowser = true;
                    break;
                case HostLauncher.DetachedFlag:
                    detached = true;
                    break;
                case "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var value) && value is > 0 and < 65536:
                    port = value;
                    i++;
                    break;
                default:
                    Console.Error.WriteLine($"Invalid argument '{args[i]}'. Usage: clipmcp host [--port <port>] [--open]");
                    return false;
            }
        }

        return true;
    }
}
