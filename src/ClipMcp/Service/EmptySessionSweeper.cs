using ClipMcp.Storage;
using Microsoft.Extensions.Hosting;

namespace ClipMcp.Service;

/// <summary>
/// Forgets sessions that have had no entries for longer than configured. Deleting entries sweeps
/// right away; this catches the time passing in between (at start, then every hour).
/// </summary>
public sealed class EmptySessionSweeper(HistoryStore store) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                store.SweepEmptySessions();
            }
            catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException)
            {
                Console.Error.WriteLine($"clipmcp: could not clean up empty sessions: {ex.Message}");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
