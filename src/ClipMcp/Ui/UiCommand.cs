using System.Net.Http.Json;
using ClipMcp.Clipboard;
using ClipMcp.Configuration;
using ClipMcp.Core;
using ClipMcp.Storage;
using ClipMcp.Tray;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClipMcp.Ui;

/// <summary><c>clipmcp ui</c>: long-running local web server for the history, plus (later) a tray icon.</summary>
public static class UiCommand
{
    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; connect-src 'self'; frame-src 'self'; base-uri 'none'; form-action 'none'";

    public static async Task<int> RunAsync(string[] args)
    {
        var config = AppConfig.Load();
        if (!TryParseArguments(args, config.UiPort, out var port, out var openBrowser))
        {
            return 2;
        }

        var useIPv6 = LoopbackAddress.IsIPv6Usable();
        var url = LoopbackAddress.GetBrowserUrl(useIPv6, port);

        // Single instance: if the UI already runs, just bring it up in the browser.
        if (await IsAlreadyRunningAsync(port))
        {
            Console.WriteLine($"clipmcp UI is already running: {url}");
            if (openBrowser)
            {
                BrowserLauncher.TryOpen(url);
            }

            return 0;
        }

        var store = new HistoryStore(AppPaths.DatabasePath, config.MaxEntries);
        store.Compact();

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            foreach (var address in LoopbackAddress.GetListenAddresses(useIPv6))
            {
                kestrel.Listen(address, port);
            }
        });

        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));
        builder.Services
            .AddSingleton(store)
            .AddSingleton(ClipboardFactory.Create())
            .AddSingleton(services => new ClipService(store, services.GetRequiredService<IClipboard>(), config.MaxEntryBytes))
            .AddSingleton<ChangeNotifier>()
            .AddHostedService(services => services.GetRequiredService<ChangeNotifier>());

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var origin = request.Headers.Origin.Count > 0 ? request.Headers.Origin.ToString() : null;
            if (!LocalRequestGuard.IsAllowed(request.Method, request.Host.Host, origin, port))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers.CacheControl = "no-store";
            await next(context);
        });
        UiEndpoints.Map(app);

        try
        {
            await app.StartAsync();
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"Could not listen on port {port}: {ex.Message}");
            Console.Error.WriteLine("Use --port or the uiPort setting to choose another port.");
            return 1;
        }

        Console.WriteLine($"clipmcp history UI: {url}  (Ctrl+C to stop)");
        if (openBrowser && !BrowserLauncher.TryOpen(url))
        {
            Console.WriteLine("Could not open a browser; open the address above manually.");
        }

        using var tray = TrayIconFactory.Create();
        var trayController = new TrayController(
            tray,
            app.Services.GetRequiredService<ClipService>(),
            app.Services.GetRequiredService<ChangeNotifier>(),
            openHistory: () => BrowserLauncher.TryOpen(url),
            quit: app.Lifetime.StopApplication);
        var trayTask = trayController.RunAsync(app.Lifetime.ApplicationStopping);

        await app.WaitForShutdownAsync();
        await trayTask;
        return 0;
    }

    private static bool TryParseArguments(string[] args, int defaultPort, out int port, out bool openBrowser)
    {
        port = defaultPort;
        openBrowser = true;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--no-browser":
                    openBrowser = false;
                    break;
                case "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var value) && value is > 0 and < 65536:
                    port = value;
                    i++;
                    break;
                default:
                    Console.Error.WriteLine($"Invalid argument '{args[i]}'. Usage: clipmcp ui [--port <port>] [--no-browser]");
                    return false;
            }
        }

        return true;
    }

    private static async Task<bool> IsAlreadyRunningAsync(int port)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
        try
        {
            var info = await client.GetFromJsonAsync($"http://127.0.0.1:{port}/api/info", AppJsonContext.Default.InfoResponse);
            return info?.Name == AppInfo.Name;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
