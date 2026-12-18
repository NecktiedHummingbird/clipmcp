using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace ClipMcp.Clipboard;

/// <summary>
/// Linux (Wayland) clipboard via <c>wl-copy</c> from the wl-clipboard package.
/// </summary>
/// <remarks>
/// wl-copy forks a background process that keeps serving the content after we exit.
/// That child inherits stdout/stderr, so we never hand it our own stdout (the MCP
/// protocol channel) or a pipe we would wait on: a small shell wrapper sends stdout
/// to /dev/null and stderr to a temporary file.
/// Wayland offers one MIME type per wl-copy call, so HTML is set as text/html only.
/// </remarks>
[SupportedOSPlatform("linux")]
public sealed class WaylandClipboard : IClipboard
{
    private const string WlCopy = "wl-copy";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task SetAsync(ClipboardPayload payload, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            throw new ClipboardException("No Wayland session found (WAYLAND_DISPLAY is not set). Only Wayland is supported on Linux.");
        }

        if (FindOnPath(WlCopy) is null)
        {
            throw new ClipboardException("'wl-copy' was not found. Please install the wl-clipboard package.");
        }

        var (mimeType, data) = payload switch
        {
            { Png: { } png } => ("image/png", png),
            { Html: { } html } => ("text/html", Encoding.UTF8.GetBytes(html)),
            { Text: { } text } => ("text/plain;charset=utf-8", Encoding.UTF8.GetBytes(text)),
            _ => throw new ArgumentException("The payload is empty.", nameof(payload)),
        };

        var errorFile = Path.GetTempFileName();
        try
        {
            var startInfo = new ProcessStartInfo("/bin/sh")
            {
                RedirectStandardInput = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add("exec wl-copy \"$@\" >/dev/null 2>\"$CLIPMCP_WLCOPY_ERR\"");
            startInfo.ArgumentList.Add(WlCopy); // becomes $0
            startInfo.ArgumentList.Add("--type");
            startInfo.ArgumentList.Add(mimeType);
            startInfo.Environment["CLIPMCP_WLCOPY_ERR"] = errorFile;

            using var process = Process.Start(startInfo)
                ?? throw new ClipboardException("Could not start wl-copy.");

            // wl-copy reads all of stdin before it forks, so closing stdin finishes the hand-over.
            await process.StandardInput.BaseStream.WriteAsync(data, cancellationToken);
            process.StandardInput.Close();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw new ClipboardException("wl-copy did not finish in time.");
            }

            if (process.ExitCode != 0)
            {
                var error = (await File.ReadAllTextAsync(errorFile, cancellationToken)).Trim();
                throw new ClipboardException($"wl-copy failed (exit code {process.ExitCode}): {error}");
            }
        }
        finally
        {
            File.Delete(errorFile);
        }
    }

    private static string? FindOnPath(string fileName) =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => Path.Combine(directory, fileName))
            .FirstOrDefault(File.Exists);
}
