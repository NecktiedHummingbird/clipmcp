using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using ClipMcp.Imaging;

namespace ClipMcp.Clipboard;

/// <summary>
/// Windows clipboard via the Win32 API. Several formats are placed at once, so every
/// application can pick the richest one it understands:
/// text → CF_UNICODETEXT; HTML → "HTML Format" (+ CF_UNICODETEXT fallback);
/// image → "PNG" (+ CF_DIB for applications that only take bitmaps).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsClipboard : IClipboard
{
    private const uint CfUnicodeText = 13;
    private const uint CfDib = 8;
    private const uint GmemMoveable = 0x0002;

    public Task SetAsync(ClipboardPayload payload, CancellationToken cancellationToken = default)
    {
        // Prepare all data before opening the clipboard, so it stays locked as briefly as possible.
        var formats = new List<(uint Format, byte[] Data)>();

        if (payload.Png is { } png)
        {
            formats.Add((RegisterClipboardFormatW("PNG"), png));
            if (PngDecoder.TryDecodeBgra(png, out var width, out var height, out var bgra))
            {
                formats.Add((CfDib, Dib.Create(width, height, bgra)));
            }
        }
        else
        {
            if (payload.Html is { } html)
            {
                formats.Add((RegisterClipboardFormatW("HTML Format"), [.. CfHtml.Build(html), 0]));
            }

            if (payload.Text is { } text)
            {
                formats.Add((CfUnicodeText, Encoding.Unicode.GetBytes(text + '\0')));
            }
        }

        if (formats.Count == 0)
        {
            throw new ArgumentException("The payload is empty.", nameof(payload));
        }

        OpenClipboardWithRetry(cancellationToken);
        try
        {
            if (!EmptyClipboard())
            {
                throw new ClipboardException($"EmptyClipboard failed (error {Marshal.GetLastPInvokeError()}).");
            }

            foreach (var (format, data) in formats)
            {
                SetData(format, data);
            }
        }
        finally
        {
            CloseClipboard();
        }

        return Task.CompletedTask;
    }

    /// <summary>Another application may hold the clipboard for a moment; try again briefly.</summary>
    private static void OpenClipboardWithRetry(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if (OpenClipboard(0))
            {
                return;
            }

            cancellationToken.WaitHandle.WaitOne(50);
            cancellationToken.ThrowIfCancellationRequested();
        }

        throw new ClipboardException($"The clipboard is in use by another application (error {Marshal.GetLastPInvokeError()}).");
    }

    private static unsafe void SetData(uint format, byte[] data)
    {
        var handle = GlobalAlloc(GmemMoveable, (nuint)data.Length);
        if (handle == 0)
        {
            throw new ClipboardException("GlobalAlloc failed.");
        }

        var target = GlobalLock(handle);
        if (target == 0)
        {
            GlobalFree(handle);
            throw new ClipboardException("GlobalLock failed.");
        }

        data.CopyTo(new Span<byte>((void*)target, data.Length));
        GlobalUnlock(handle);

        // On success the clipboard owns the memory; on failure we must free it.
        if (SetClipboardData(format, handle) == 0)
        {
            GlobalFree(handle);
            throw new ClipboardException($"SetClipboardData failed (error {Marshal.GetLastPInvokeError()}).");
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint hWndNewOwner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetClipboardData(uint uFormat, nint hMem);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string lpszFormat);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalAlloc(uint uFlags, nuint dwBytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalLock(nint hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalFree(nint hMem);
}
