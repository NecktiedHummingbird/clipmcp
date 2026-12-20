namespace ClipMcp.Notifications;

/// <summary>Kept out of the Linux notifier so it can be tested on every platform.</summary>
public static class NotificationMarkup
{
    /// <summary>Bodies may be read as a small markup subset (KDE, GNOME); show the text as it is.</summary>
    public static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
