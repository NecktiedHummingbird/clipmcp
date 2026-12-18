namespace ClipMcp.Clipboard;

public static class ClipboardFactory
{
    /// <summary>Returns the clipboard implementation for the current operating system.</summary>
    public static IClipboard Create()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsClipboard();
        }

        if (OperatingSystem.IsMacOS())
        {
            return new MacClipboard();
        }

        if (OperatingSystem.IsLinux())
        {
            return new WaylandClipboard();
        }

        throw new PlatformNotSupportedException($"Clipboard access is not supported on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}.");
    }
}
