using ClipMcp.Storage;
using Microsoft.Extensions.Hosting;

namespace ClipMcp.Ui;

/// <summary>
/// Polls the database for commits from any process (MCP servers, this UI) and wakes up
/// everyone waiting in <see cref="WaitForChangeAsync"/> (SSE clients, tray menu).
/// </summary>
public sealed class ChangeNotifier(HistoryStore store) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private TaskCompletionSource _nextChange = NewSignal();

    public Task WaitForChangeAsync(CancellationToken cancellationToken) =>
        Volatile.Read(ref _nextChange).Task.WaitAsync(cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var monitor = store.CreateChangeMonitor();
        using var timer = new PeriodicTimer(PollInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (monitor.HasChanged())
            {
                Interlocked.Exchange(ref _nextChange, NewSignal()).TrySetResult();
            }
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
