using ClipMcp.Core;
using ClipMcp.Model;
using ClipMcp.Ui;

namespace ClipMcp.Tray;

/// <summary>What the tray menu entries do; injected so the menu can be tested without a host.</summary>
public sealed record TrayActions(
    Action OpenHistory,
    Action<long> Copy,
    Func<bool> IsAutostartEnabled,
    Action<bool> SetAutostart,
    Action Quit);

/// <summary>
/// Keeps the tray menu in sync with the history: open the UI, copy a recent entry again,
/// toggle autostart, quit the host.
/// </summary>
public sealed class TrayController(ITrayIcon tray, ClipService service, ChangeNotifier notifier, TrayActions actions)
{
    public const int RecentEntryCount = 8;
    private const int MaxLabelLength = 50;

    /// <summary>Shows the icon and updates its menu on every history change until cancelled.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        bool shown;
        try
        {
            shown = await tray.ShowAsync(AppInfo.Name, actions.OpenHistory, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.Error.WriteLine($"Tray icon not available: {ex.Message}");
            return;
        }

        if (!shown)
        {
            Console.Error.WriteLine("No system tray found; running without a tray icon.");
            return;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            UpdateMenu();
            try
            {
                await notifier.WaitForChangeAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void UpdateMenu()
    {
        var recent = service.Store.List(new HistoryQuery { Limit = RecentEntryCount });
        var menuActions = actions with
        {
            // Changing autostart does not touch the history, so refresh the checkmark directly.
            SetAutostart = enabled =>
            {
                actions.SetAutostart(enabled);
                UpdateMenu();
            },
        };
        tray.SetMenu(BuildMenu(recent, menuActions));
    }

    internal static IReadOnlyList<TrayMenuItem> BuildMenu(IReadOnlyList<ClipSummary> recent, TrayActions actions)
    {
        var items = new List<TrayMenuItem> { new("Open history in browser", actions.OpenHistory), TrayMenuItem.Separator };

        items.AddRange(recent.Count == 0
            ? [new TrayMenuItem("(history is empty)")]
            : recent.Select(entry => new TrayMenuItem(Label(entry), () => actions.Copy(entry.Id))));

        var autostart = actions.IsAutostartEnabled();
        items.Add(TrayMenuItem.Separator);
        items.Add(new TrayMenuItem("Start at login", () => actions.SetAutostart(!autostart), IsChecked: autostart));
        items.Add(new TrayMenuItem("Quit", actions.Quit));
        return items;
    }

    private static string Label(ClipSummary entry)
    {
        var title = entry.Title.ReplaceLineEndings(" ");
        if (title.Length > MaxLabelLength)
        {
            title = title[..(MaxLabelLength - 1)] + "…";
        }

        return (entry.Pinned ? "📌 " : string.Empty) + title;
    }
}
