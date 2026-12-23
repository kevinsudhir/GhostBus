using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Running;

/// <summary>Deletes detailed live positions after a week. Alerts, trip results and replays are kept.</summary>
public sealed partial class RetentionService(
    IDbContextFactory<GhostBusDb> databases, TimeProvider time, ILogger<RetentionService> logger) : BackgroundService
{
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    public async Task CleanUpAsync(CancellationToken ct)
    {
        var cutoff = time.GetUtcNow() - KeepFor;
        await using var db = await databases.CreateDbContextAsync(ct);
        db.AllowBackgroundWork();
        var runs = await db.Runs.AsNoTracking()
            .Where(run => run.Kind == RunKind.Live && run.TimetableVersionId != null && run.StartedAt < cutoff)
            .ToListAsync(ct);
        foreach (var run in runs)
        {
            await db.BusPositions.Where(p => p.RunId == run.Id && p.RecordedAt < cutoff).ExecuteDeleteAsync(ct);
            await db.FeedSnapshots.Where(s => s.RunId == run.Id && s.TakenAt < cutoff).ExecuteDeleteAsync(ct);

            // A run lasts a day at most. Once all of it has expired, its timetable can be deleted as well.
            if (run.StartedAt <= cutoff.AddDays(-1))
            {
                await db.Runs.Where(r => r.Id == run.Id)
                    .ExecuteUpdateAsync(r => r.SetProperty(x => x.TimetableVersionId, (int?)null), ct);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                await CleanUpAsync(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(error);
            }

            await Task.Delay(Interval, time, stoppingToken);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Could not delete old positions. Trying again tomorrow")]
    private partial void LogFailed(Exception error);
}
