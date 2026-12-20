using System.Text;
using ClipMcp.Model;

namespace ClipMcp.Notifications;

/// <summary>
/// Tells the user when an agent copied something. Copies shortly after each other update one
/// notification ("3 entries copied") instead of showing one after another. Only the titles are
/// shown, never the content: it can be long or confidential, and desktops keep a notification history.
/// </summary>
public sealed class CopyNotifications(
    IDesktopNotifier notifier, Func<bool> isEnabled, Func<NotificationTexts> texts, TimeProvider? timeProvider = null)
{
    /// <summary>Copies within this time of the previous one are grouped into one notification.</summary>
    public static readonly TimeSpan GroupWindow = TimeSpan.FromSeconds(10);

    internal const int MaxTitlesShown = 3;
    private const int MaxTitleLength = 80;

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly Lock _lock = new();
    private readonly List<ClipEntry> _group = [];
    private DateTimeOffset _lastCopy = DateTimeOffset.MinValue;

    /// <summary>Called after an agent's copy was recorded.</summary>
    public void OnCopied(ClipEntry entry)
    {
        try
        {
            if (!isEnabled())
            {
                return;
            }

            DesktopNotification notification;
            lock (_lock)
            {
                var now = _time.GetUtcNow();
                var grouped = now - _lastCopy <= GroupWindow && _group.Count > 0;
                if (!grouped)
                {
                    _group.Clear();
                }

                _group.Add(entry);
                _lastCopy = now;
                notification = Compose(_group, texts()) with { ReplacesPrevious = grouped };
            }

            notifier.Show(notification);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not show a notification: {ex.Message}");
        }
    }

    /// <summary>
    /// One entry: who copied and its title. Several: how many, and the latest titles.
    /// A click selects the newest entry.
    /// </summary>
    internal static DesktopNotification Compose(IReadOnlyList<ClipEntry> entries, NotificationTexts texts)
    {
        if (entries.Count == 1)
        {
            var entry = entries[0];
            var summary = string.IsNullOrWhiteSpace(entry.Agent) ? texts.Copied : string.Format(texts.CopiedBy, entry.Agent);
            return new DesktopNotification(summary, Shorten(entry.Title), texts.OpenHistory, EntryId: entry.Id);
        }

        var body = new StringBuilder();
        foreach (var entry in entries.AsEnumerable().Reverse().Take(MaxTitlesShown))
        {
            body.Append(body.Length == 0 ? "" : "\n").Append("• ").Append(Shorten(entry.Title));
        }

        if (entries.Count > MaxTitlesShown)
        {
            body.Append("\n…");
        }

        return new DesktopNotification(
            string.Format(texts.CopiedMany, entries.Count), body.ToString(), texts.OpenHistory, EntryId: entries[^1].Id);
    }

    private static string Shorten(string title)
    {
        var line = string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= MaxTitleLength ? line : line[..(MaxTitleLength - 1)] + "…";
    }
}
