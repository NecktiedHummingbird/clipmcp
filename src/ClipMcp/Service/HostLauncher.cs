using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ClipMcp.Service;

/// <summary>Starts the host as a background process that outlives the caller.</summary>
public static partial class HostLauncher
{
    /// <summary>Internal flag: the host detaches from the starting process and logs to host.log.</summary>
    public const string DetachedFlag = "--detached";

    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Starts the host if it is not running and waits until it answers.</summary>
    public static async Task<Ui.InfoResponse> EnsureRunningAsync(HostClient client, CancellationToken cancellationToken = default)
    {
        if (await client.TryGetInfoAsync(cancellationToken) is { } running)
        {
            return running;
        }

        var (fileName, arguments) = SelfCommand.Create("host", DetachedFlag);
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            // Never hand our own stdin/stdout (in serve mode: the MCP channel) to the host.
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using (Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the clipmcp host."))
        {
            // Disposing only closes our ends of the pipes; the host keeps running.
        }

        var deadline = DateTime.UtcNow + StartTimeout;
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, cancellationToken);
            if (await client.TryGetInfoAsync(cancellationToken) is { } info)
            {
                return info;
            }
        }

        throw new TimeoutException($"The clipmcp host did not start within {StartTimeout.TotalSeconds:0} seconds. See {Configuration.AppPaths.LogPath}.");
    }

    /// <summary>
    /// Called by the host itself when started with <see cref="DetachedFlag"/>: leaves the
    /// starter's session (so closing an agent or terminal does not stop it) and writes
    /// its output to the log file instead of the inherited pipes.
    /// </summary>
    public static void DetachCurrentProcess(string logPath)
    {
        if (OperatingSystem.IsWindows())
        {
            FreeConsole(); // started by autostart: do not keep a console window open
        }
        else
        {
            setsid();
        }

        var log = new StreamWriter(new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
        Console.SetOut(log);
        Console.SetError(log);
    }

    [LibraryImport("libc", SetLastError = true)]
    private static partial int setsid();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeConsole();
}
