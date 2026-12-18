namespace ClipMcp.Tray;

/// <summary>One entry of the tray menu. A label of "-" is a separator.</summary>
public sealed record TrayMenuItem(string Label, Action? OnClick = null, bool? IsChecked = null)
{
    public static TrayMenuItem Separator { get; } = new("-");

    public bool IsSeparator => Label == "-";
}

/// <summary>
/// System tray / menu bar icon of the UI process. Implementations per platform follow in phase 2
/// (Linux StatusNotifierItem over D-Bus, Windows Shell_NotifyIcon, macOS NSStatusBar).
/// </summary>
public interface ITrayIcon : IDisposable
{
    /// <summary>False if this platform or desktop has no tray; the UI then runs without one.</summary>
    bool IsSupported { get; }

    /// <param name="tooltip">Text shown when hovering the icon.</param>
    /// <param name="onActivate">Called on a primary click on the icon.</param>
    void Show(string tooltip, Action onActivate);

    void SetMenu(IReadOnlyList<TrayMenuItem> items);
}

/// <summary>Used where no tray implementation exists (yet).</summary>
public sealed class NullTrayIcon : ITrayIcon
{
    public bool IsSupported => false;

    public void Show(string tooltip, Action onActivate)
    {
    }

    public void SetMenu(IReadOnlyList<TrayMenuItem> items)
    {
    }

    public void Dispose()
    {
    }
}

public static class TrayIconFactory
{
    public static ITrayIcon Create() => new NullTrayIcon();
}
