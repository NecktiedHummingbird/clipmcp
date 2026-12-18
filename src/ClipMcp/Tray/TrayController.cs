using ClipMcp.Core;
using ClipMcp.Model;
using ClipMcp.Ui;

namespace ClipMcp.Tray;

/// <summary>Keeps the tray menu in sync with the history: open UI, recent entries, quit.</summary>
public sealed class TrayController(ITrayIcon tray, ClipService service, ChangeNotifier notifier, Action openHistory, Action quit)
{
    public const int RecentEntryCount = 8;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!tray.IsSupported)
        {
            return;
        }

        tray.Show(AppInfo.Name, openHistory);
        while (!cancellationToken.IsCancellationRequested)
        {
            var recent = service.Store.List(new HistoryQuery { Limit = RecentEntryCount });
            tray.SetMenu(BuildMenu(recent, openHistory, Copy, quit));

            try
            {
                await notifier.WaitForChangeAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        void Copy(long id) => _ = service.RestoreAsync(id, CancellationToken.None);
    }

    internal static IReadOnlyList<TrayMenuItem> BuildMenu(
        IReadOnlyList<ClipSummary> recent, Action openHistory, Action<long> copy, Action quit)
    {
        var items = new List<TrayMenuItem> { new("Open history in browser", openHistory), TrayMenuItem.Separator };

        items.AddRange(recent.Count == 0
            ? [new TrayMenuItem("(history is empty)")]
            : recent.Select(entry => new TrayMenuItem((entry.Pinned ? "📌 " : string.Empty) + entry.Title, () => copy(entry.Id))));

        items.Add(TrayMenuItem.Separator);
        items.Add(new TrayMenuItem("Quit", quit));
        return items;
    }
}
