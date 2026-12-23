using System.Diagnostics;
using GhostBus.Core;
using GhostBus.Core.Detection;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.History;
using GhostBus.Web.Timetables;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Running;

/// <summary>
/// Feeds bus data through the tracker, saving each result before showing it. A run that was interrupted
/// carries on where it stopped.
/// </summary>
public sealed partial class RunProcessor(
    IDbContextFactory<GhostBusDb> databases, TrackingOptions options, TimeProvider time, ILogger<RunProcessor> logger)
{
    /// <summary>Longer than almost any bus trip, so every trip still running is remembered.</summary>
    private static readonly TimeSpan RestoreWindow = TimeSpan.FromHours(3);

    private static readonly TimeSpan SummaryInterval = TimeSpan.FromMinutes(15);

    public async Task RunAsync(Guid runId, IPositionSource source, IUpdateSink sink, CancellationToken ct)
    {
        var (run, timetable, tracker, recent, processedUntil) = await RestoreAsync(runId, ct);

        // Loading a timetable leaves several times its size in temporary objects. This happens once a day, or
        // once a demo loop, and handing the memory back now keeps the application well inside a small container.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive);

        var hasBegun = false;
        var nextSummary = DateTimeOffset.MinValue;
        await foreach (var (snapshot, problem) in source.ReadAsync(ct))
        {
            if (snapshot.TakenAt <= processedUntil)
            {
                continue;
            }

            var startedAt = Stopwatch.GetTimestamp();
            var update = tracker.Process(snapshot);
            await SaveAsync(runId, snapshot, update, ct);
            GhostBusMetrics.SnapshotTime.Record(Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds);
            LogProcessed(runId, snapshot.TakenAt, update.Changed.Count, update.Alerts.Count);
            if (run.Kind == RunKind.Live && update.At >= nextSummary)
            {
                await SummariseAsync(runId, ct);
                nextSummary = update.At + SummaryInterval;
            }

            if (update.At < run.VisibleFrom)
            {
                recent.Add(update.Changed, update.At);
                continue;
            }

            if (!hasBegun)
            {
                await sink.BeginAsync(run, timetable, tracker.Buses, recent.All, tracker.OpenAlerts, ct);
                hasBegun = true;
            }

            await sink.PublishAsync(update, problem, ct);
        }

        if (run.Kind != RunKind.DemoLoop)
        {
            await SummariseAsync(runId, ct);
        }

        await using var db = await databases.CreateDbContextAsync(ct);
        await db.Runs.Where(r => r.Id == runId).ExecuteUpdateAsync(r => r.SetProperty(x => x.CompletedAt, time.GetUtcNow()), ct);
    }

    private async Task SummariseAsync(Guid runId, CancellationToken ct)
    {
        await using var db = await databases.CreateDbContextAsync(ct);
        await DailySummaryBuilder.BuildAsync(db, runId, ct);
    }

    /// <summary>Rebuilds the tracker by giving it the most recent stored positions again.</summary>
    private async Task<(RunEntity Run, ITimetable Timetable, CityTracker Tracker, RecentPositions Recent, DateTimeOffset? ProcessedUntil)>
        RestoreAsync(Guid runId, CancellationToken ct)
    {
        var recent = new RecentPositions();
        await using var db = await databases.CreateDbContextAsync(ct);
        var run = await db.Runs.AsNoTracking().SingleAsync(r => r.Id == runId, ct);
        var versionId = run.TimetableVersionId ?? throw new InvalidOperationException($"The timetable for run {runId} has been deleted.");
        var timetable = await new TimetableStore(db, time).LoadVersionAsync(versionId, run.ServiceDate, ct);
        var tracker = new CityTracker(timetable, options);

        var processedUntil = await db.FeedSnapshots.Where(s => s.RunId == runId).MaxAsync(s => (DateTimeOffset?)s.TakenAt, ct);
        if (processedUntil is not { } last)
        {
            return (run, timetable, tracker, recent, null);
        }

        var from = last - RestoreWindow;
        var positions = (await db.BusPositions.AsNoTracking()
                .Where(p => p.RunId == runId && p.SnapshotAt >= from)
                .OrderBy(p => p.VehicleId)
                .ToListAsync(ct))
            .ToLookup(p => p.SnapshotAt, ToRawPosition);
        var snapshots = await db.FeedSnapshots.AsNoTracking()
            .Where(s => s.RunId == runId && s.TakenAt >= from)
            .OrderBy(s => s.TakenAt)
            .ToListAsync(ct);
        foreach (var snapshot in snapshots)
        {
            var update = tracker.Process(new FeedSnapshot(snapshot.TakenAt, snapshot.Succeeded, [.. positions[snapshot.TakenAt]]));
            recent.Add(update.Changed, update.At);
        }

        await CloseForgottenAlertsAsync(db, runId, tracker, last, ct);
        LogRestored(runId, tracker.Buses.Count, tracker.OpenAlerts.Count);
        return (run, timetable, tracker, recent, last);
    }

    /// <summary>An alert that the rebuilt tracker does not know about would otherwise stay open for ever.</summary>
    private static async Task CloseForgottenAlertsAsync(
        GhostBusDb db, Guid runId, CityTracker tracker, DateTimeOffset now, CancellationToken ct)
    {
        var known = tracker.OpenAlerts.Select(alert => alert.Id).ToList();
        var forgotten = await db.Alerts
            .Where(a => a.RunId == runId && a.Outcome == AlertOutcome.Open && !known.Contains(a.AlertId))
            .ToListAsync(ct);
        foreach (var alert in forgotten)
        {
            alert.Outcome = alert.Kind == AlertKind.PossibleGhost ? AlertOutcome.Unclear : AlertOutcome.Resolved;
            alert.ClosedAt = now;
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task SaveAsync(Guid runId, FeedSnapshot snapshot, CityUpdate update, CancellationToken ct)
    {
        await using var db = await databases.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.FeedSnapshots.Add(new FeedSnapshotEntity { RunId = runId, TakenAt = snapshot.TakenAt, Succeeded = snapshot.Succeeded });
        foreach (var alert in update.Alerts)
        {
            await SaveAlertAsync(db, runId, alert, ct);
        }

        foreach (var check in update.Checks)
        {
            await SaveCheckAsync(db, runId, check, ct);
        }

        await db.SaveChangesAsync(ct);
        await BusPositionWriter.WriteAsync(db, runId, snapshot, update.Changed, ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task SaveAlertAsync(GhostBusDb db, Guid runId, Alert alert, CancellationToken ct)
    {
        var stored = await db.Alerts.FindAsync([runId, alert.Id], ct);
        if (stored is null)
        {
            db.Alerts.Add(new AlertEntity
            {
                RunId = runId,
                AlertId = alert.Id,
                Kind = alert.Kind,
                Outcome = alert.Outcome,
                RouteId = alert.RouteId,
                RouteName = alert.RouteName,
                Message = alert.Message,
                Location = alert.Location.ToPoint(),
                RaisedAt = alert.RaisedAt,
                ClosedAt = alert.ClosedAt,
                TripId = alert.Trip?.TripId,
                ServiceDate = alert.Trip?.ServiceDate,
                VehicleIds = [.. alert.VehicleIds],
            });
            return;
        }

        // The time it was first raised is kept, because a tracker rebuilt after a restart may notice it later.
        stored.Outcome = alert.Outcome;
        stored.Message = alert.Message;
        stored.Location = alert.Location.ToPoint();
        stored.ClosedAt = alert.ClosedAt;
    }

    private static async Task SaveCheckAsync(GhostBusDb db, Guid runId, TripCheck check, CancellationToken ct)
    {
        var stored = await db.TripStatuses.FindAsync([runId, check.Trip.TripId, check.Trip.ServiceDate], ct);
        if (stored is null)
        {
            db.TripStatuses.Add(new TripStatusEntity
            {
                RunId = runId,
                TripId = check.Trip.TripId,
                ServiceDate = check.Trip.ServiceDate,
                RouteId = check.RouteId,
                StartsAt = check.Start,
                Result = check.Result,
                At = check.At,
            });
            return;
        }

        stored.Result = check.Result;
        stored.At = check.At;
    }

    private static RawPosition ToRawPosition(BusPositionEntity position) => new(
        position.VehicleId, position.Location.ToGeoPoint(), position.Bearing, position.RecordedAt,
        position.ReportedTripId, position.ReportedServiceDate);

    [LoggerMessage(LogLevel.Debug, "Run {RunId} processed {SnapshotAt}: {Buses} buses moved, {Alerts} alerts changed")]
    private partial void LogProcessed(Guid runId, DateTimeOffset snapshotAt, int buses, int alerts);

    [LoggerMessage(LogLevel.Information, "Restored run {RunId} with {Buses} buses and {Alerts} open alerts")]
    private partial void LogRestored(Guid runId, int buses, int alerts);
}
