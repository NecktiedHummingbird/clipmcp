namespace ClipMcp.Clipboard.Wayland;

/// <remarks>Always a POSIX path: <see cref="Path"/> would use '\' when the code runs on Windows (tests).</remarks>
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

        if (display.StartsWith('/'))
        {
            return display;
        }

        var runtimeDir = getEnvironmentVariable("XDG_RUNTIME_DIR");
        return string.IsNullOrEmpty(runtimeDir) ? null : $"{runtimeDir.TrimEnd('/')}/{display}";
    }
}
