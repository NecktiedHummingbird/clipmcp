namespace ClipMcp.Notifications;

/// <summary>One desktop notification.</summary>
/// <param name="Summary">The first, bold line.</param>
/// <param name="Body">Plain text below it; implementations escape it where the desktop reads markup.</param>
/// <param name="ActionLabel">What a click does ("Open history"); some desktops show it as a button.</param>
/// <param name="ReplacesPrevious">Update the last notification instead of showing another one.</param>
/// <param name="EntryId">The history entry a click selects (the newest one of a group).</param>
public sealed record DesktopNotification(
    string Summary, string Body, string ActionLabel = "", bool ReplacesPrevious = false, long? EntryId = null);

/// <summary>
/// Shows desktop notifications: Linux through org.freedesktop.Notifications, Windows through the
/// tray icon (shown as a toast). A click on a notification is reported with the notification. Callable from any
/// thread; failures are logged, never thrown.
/// </summary>
public interface IDesktopNotifier
{
    void Show(DesktopNotification notification);
}

/// <summary>Used on macOS (not supported) and when the desktop has no notification service.</summary>
public sealed class NullDesktopNotifier : IDesktopNotifier
{
    public void Show(DesktopNotification notification)
    {
    }
}

public static class DesktopNotifierFactory
{
    /// <summary>Notifications exist on Linux and Windows; macOS would need a signed app bundle.</summary>
    public static bool IsSupported => OperatingSystem.IsLinux() || OperatingSystem.IsWindows();

    /// <summary>The notifier for this platform. On Windows it needs the tray icon, which shows the toasts.</summary>
    /// <param name="tray">The host's tray icon.</param>
    /// <param name="onClick">Called with the notification the user clicked.</param>
    public static IDesktopNotifier Create(Tray.ITrayIcon tray, Action<DesktopNotification> onClick)
    {
        if (OperatingSystem.IsLinux())
        {
            return new Linux.FreedesktopNotifier(onClick);
        }

        if (OperatingSystem.IsWindows() && tray is Tray.Windows.WindowsTray windowsTray)
        {
            windowsTray.NotificationClicked = onClick;
            return windowsTray;
        }

        return new NullDesktopNotifier();
    }
}
