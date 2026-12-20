using ClipMcp.Clipboard;
using ClipMcp.Configuration;
using ClipMcp.Core;
using ClipMcp.Notifications;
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
        if (!TryParseArguments(args, out var portArgument, out var openBrowser, out var detached))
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

        // An explicitly configured port is used as is (and fails if taken); otherwise any free port will do.
        var useIPv6 = LoopbackAddress.IsIPv6Usable();
        var explicitPort = portArgument ?? config.UiPort;
        if (explicitPort is { } fixedPort && !LoopbackAddress.IsPortFree(fixedPort, useIPv6))
        {
            Console.Error.WriteLine($"Port {fixedPort} is already in use. It is configured explicitly (--port, CLIPMCP_UI_PORT or uiPort);");
            Console.Error.WriteLine("choose another one, or remove the setting to let the host pick a free port.");
            return 1;
        }

        int port;
        try
        {
            port = explicitPort ?? LoopbackAddress.FindFreePort(AppConfig.DefaultUiPort, useIPv6);
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"Could not start the host: {ex.Message}");
            return 1;
        }

        var options = new HostOptions
        {
            DatabasePath = AppPaths.DatabasePath,
            SocketPath = AppPaths.SocketPath,
            Port = port,
            UseIPv6 = useIPv6,
            MaxEntries = config.MaxEntries,
            MaxEntryBytes = config.MaxEntryBytes,
            EmptySessionDays = config.EmptySessionDays,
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
            Console.Error.WriteLine("The port was taken just now; please try again.");
            return 1;
        }

        HostApp.RestrictSocketPermissions(options.SocketPath);
        Console.WriteLine($"[{DateTimeOffset.Now:u}] clipmcp host {AppInfo.Version} running (pid {Environment.ProcessId}).");
        Console.WriteLine($"History UI: {options.UiUrl}");
        if (openBrowser && !BrowserLauncher.TryOpen(options.UiUrl))
        {
            Console.WriteLine("Could not open a browser; open the address above manually.");
        }

        var service = app.Services.GetRequiredService<ClipService>();
        var settings = app.Services.GetRequiredService<SettingsService>();
        using var tray = TrayIconFactory.Create();
        var trayController = new TrayController(
            tray,
            service,
            app.Services.GetRequiredService<ChangeNotifier>(),
            new TrayActions(
                Texts: () => TrayTexts.For(SystemLanguage.Resolve(settings.Language)),
                OpenHistory: () => BrowserLauncher.TryOpen(options.UiUrl),
                Copy: id => _ = RestoreFromTrayAsync(service, id),
                IsAutostartEnabled: Autostart.IsEnabled,
                SetAutostart: SetAutostartFromTray,
                Quit: app.Lifetime.StopApplication));
        settings.Changed += trayController.Refresh;
        var trayTask = trayController.RunAsync(app.Lifetime.ApplicationStopping);

        var notifier = DesktopNotifierFactory.Create(
            tray, onClick: clicked => BrowserLauncher.TryOpen(UiLinks.Entry(options.UiUrl, clicked.EntryId)));
        var notifications = new CopyNotifications(
            notifier,
            isEnabled: () => settings.Notifications,
            texts: () => NotificationTexts.For(SystemLanguage.Resolve(settings.Language)));
        service.Copied += notifications.OnCopied;

        await app.WaitForShutdownAsync();
        await trayTask;
        if (!ReferenceEquals(notifier, tray))
        {
            (notifier as IDisposable)?.Dispose(); // on Windows the notifier is the tray, disposed below
        }
        (app.Services.GetRequiredService<IClipboard>() as IDisposable)?.Dispose();
        Console.WriteLine($"[{DateTimeOffset.Now:u}] clipmcp host stopped.");
        return 0;
    }

    private static async Task RestoreFromTrayAsync(ClipService service, long id)
    {
        try
        {
            await service.RestoreAsync(id, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not copy entry {id} from the tray: {ex.Message}");
        }
    }

    private static void SetAutostartFromTray(bool enabled)
    {
        try
        {
            if (enabled)
            {
                Autostart.Enable();
            }
            else
            {
                Autostart.Disable();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Console.Error.WriteLine($"Could not change autostart: {ex.Message}");
        }
    }

    private static bool TryParseArguments(string[] args, out int? port, out bool openBrowser, out bool detached)
    {
        port = null;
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
