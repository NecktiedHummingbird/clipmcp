namespace ClipMcp.Clipboard.Wayland;

public static class WaylandSocketPath
{
    /// <summary>Path of the compositor socket, or null if this is no Wayland session.</summary>
    public static string? Resolve(Func<string, string?> getEnvironmentVariable)
    {
        var display = getEnvironmentVariable("WAYLAND_DISPLAY");
        if (string.IsNullOrEmpty(display))
        {
            return null;
        }

        if (Path.IsPathRooted(display))
        {
            return display;
        }

        var runtimeDir = getEnvironmentVariable("XDG_RUNTIME_DIR");
        return string.IsNullOrEmpty(runtimeDir) ? null : Path.Combine(runtimeDir, display);
    }
}
