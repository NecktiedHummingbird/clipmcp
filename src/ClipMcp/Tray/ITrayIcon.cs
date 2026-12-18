namespace ClipMcp.Tray;

/// <summary>
/// One entry of the tray menu. A label of "-" is a separator. Entries without
/// <see cref="OnClick"/> are shown disabled; <see cref="IsChecked"/> adds a checkmark toggle.
/// </summary>
public sealed record TrayMenuItem(string Label, Action? OnClick = null, bool? IsChecked = null)
{
    public static TrayMenuItem Separator { get; } = new("-");

    public bool IsSeparator => Label == "-";

    public bool IsEnabled => OnClick is not null;
}

/// <summary>
/// System tray / menu bar icon of the host: Linux StatusNotifierItem over D-Bus,
/// Windows Shell_NotifyIcon, macOS NSStatusBar. Implementations run their own UI thread
/// (or use the main thread on macOS), so every method may be called from any thread.
/// </summary>
public interface ITrayIcon : IDisposable
{
    /// <summary>Shows the icon.</summary>
    /// <param name="tooltip">Text shown when hovering the icon.</param>
    /// <param name="onActivate">Called on a primary (left) click, where the platform has one.</param>
    /// <returns>False if the desktop has no tray; the host then runs without one.</returns>
    Task<bool> ShowAsync(string tooltip, Action onActivate, CancellationToken cancellationToken);

    /// <summary>Replaces the menu.</summary>
    void SetMenu(IReadOnlyList<TrayMenuItem> items);

    /// <summary>Sets the description shown with the app name when hovering the icon.</summary>
    void SetTooltip(string description);
}

/// <summary>Used where no tray implementation exists, and when the tray is disabled.</summary>
public sealed class NullTrayIcon : ITrayIcon
{
    public Task<bool> ShowAsync(string tooltip, Action onActivate, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    public void SetMenu(IReadOnlyList<TrayMenuItem> items)
    {
    }

    public void SetTooltip(string description)
    {
    }

    public void Dispose()
    {
    }
}

public static class TrayIconFactory
{
    /// <summary>The tray icon for this platform; none if <c>CLIPMCP_NO_TRAY=1</c> is set.</summary>
    public static ITrayIcon Create()
    {
        if (Environment.GetEnvironmentVariable("CLIPMCP_NO_TRAY") == "1")
        {
            return new NullTrayIcon();
        }

        if (OperatingSystem.IsLinux())
        {
            return new Linux.StatusNotifierTray();
        }

        if (OperatingSystem.IsWindows())
        {
            return new Windows.WindowsTray();
        }

        if (OperatingSystem.IsMacOS())
        {
            return new Mac.MacTray();
        }

        return new NullTrayIcon();
    }
}
