using ClipMcp.Configuration;
using ClipMcp.Ui;

namespace ClipMcp.Service;

/// <summary>Small commands that talk to the host: ui, stop, status.</summary>
public static class ControlCommands
{
    /// <summary><c>clipmcp ui</c>: starts the host if needed (an explicit user action) and opens the history.</summary>
    public static async Task<int> OpenUiAsync()
    {
        using var client = new HostClient(AppPaths.SocketPath);
        var info = await HostLauncher.EnsureRunningAsync(client);
        Console.WriteLine($"History UI: {info.UiUrl}");
        if (!BrowserLauncher.TryOpen(new Uri(info.UiUrl)))
        {
            Console.WriteLine("Could not open a browser; open the address above manually.");
        }

        return 0;
    }

    public static async Task<int> StopAsync()
    {
        using var client = new HostClient(AppPaths.SocketPath);
        try
        {
            await client.ShutdownAsync();
            Console.WriteLine("clipmcp host is stopping.");
            return 0;
        }
        catch (HostNotRunningException)
        {
            Console.WriteLine("clipmcp host is not running.");
            return 0;
        }
    }

    public static async Task<int> StatusAsync()
    {
        using var client = new HostClient(AppPaths.SocketPath);
        var info = await client.TryGetInfoAsync();
        if (info is null)
        {
            Console.WriteLine("clipmcp host is not running. Start it with: clipmcp host");
            return 1;
        }

        Console.WriteLine($"clipmcp host {info.Version} is running (pid {info.ProcessId}).");
        Console.WriteLine($"History UI: {info.UiUrl}");
        Console.WriteLine($"Data:       {info.DataDirectory}");
        return 0;
    }
}
