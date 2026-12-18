using ClipMcp.Core;
using ClipMcp.Model;
using ClipMcp.Ui;

namespace ClipMcp.Tray;

/// <summary>What the tray menu entries do; injected so the menu can be tested without a host.</summary>
/// <param name="Texts">The menu texts in the current language (asked on every menu update).</param>
public sealed record TrayActions(
    Func<TrayTexts> Texts,
    Action OpenHistory,
    Action<long> Copy,
    Func<bool> IsAutostartEnabled,
    Action<bool> SetAutostart,
    Action Quit);

/// <summary>
/// Keeps the tray menu in sync with the history: open the UI, copy a recent entry again,
/// toggle autostart, quit the host. <see cref="Refresh"/> rebuilds it after other changes
/// (language, autostart changed on the settings page).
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

    /// <summary>Rebuilds the menu now, e.g. after the settings changed.</summary>
    public void Refresh() => UpdateMenu();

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
        tray.SetTooltip(actions.Texts().Tooltip);
        tray.SetMenu(BuildMenu(recent, menuActions));
    }

    internal static IReadOnlyList<TrayMenuItem> BuildMenu(IReadOnlyList<ClipSummary> recent, TrayActions actions)
    {
        var texts = actions.Texts();
        var items = new List<TrayMenuItem> { new(texts.OpenHistory, actions.OpenHistory), TrayMenuItem.Separator };

        items.AddRange(recent.Count == 0
            ? [new TrayMenuItem(texts.EmptyHistory)]
            : recent.Select(entry => new TrayMenuItem(Label(entry), () => actions.Copy(entry.Id))));

        var autostart = actions.IsAutostartEnabled();
        items.Add(TrayMenuItem.Separator);
        items.Add(new TrayMenuItem(texts.StartAtLogin, () => actions.SetAutostart(!autostart), IsChecked: autostart));
        items.Add(new TrayMenuItem(texts.Quit, actions.Quit));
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
