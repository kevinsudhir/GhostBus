using GhostBus.Core.Detection;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.History;

/// <summary>Works out how each route did during a run. Building it again replaces the earlier result.</summary>
internal static class DailySummaryBuilder
{
    public static readonly TimeSpan Quarter = TimeSpan.FromMinutes(15);

    public static async Task BuildAsync(GhostBusDb db, Guid runId, CancellationToken ct)
    {
        db.AllowBackgroundWork();
        var run = await db.Runs.AsNoTracking().SingleAsync(r => r.Id == runId, ct);
        if (run.TimetableVersionId is not { } versionId)
        {
            return; // Its positions have been deleted, so the summary it already has is the best there will be.
        }

        var quarters = (await QuartersAsync(db, run, ct)).ToLookup(quarter => quarter.RouteId);
        var trips = (await TripResultsAsync(db, run, ct)).ToLookup(trip => trip.RouteId);
        var names = await db.Routes.AsNoTracking().Where(route => route.VersionId == versionId)
            .ToDictionaryAsync(route => route.RouteId, route => route.Name, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.DailyRouteSummaries.Where(summary => summary.RunId == runId).ExecuteDeleteAsync(ct);
        db.DailyRouteSummaries.AddRange(names
            .Where(route => quarters.Contains(route.Key) || trips.Contains(route.Key))
            .Select(route => Summarise(runId, route.Key, route.Value, [.. quarters[route.Key]], [.. trips[route.Key]])));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static DailyRouteSummaryEntity Summarise(
        Guid runId, string routeId, string name, IReadOnlyList<QuarterRow> quarters, IReadOnlyList<TripRow> trips) => new()
        {
            RunId = runId,
            RouteId = routeId,
            RouteName = name,
            Updates = quarters.Sum(quarter => quarter.Updates),
            OnTimeUpdates = quarters.Sum(quarter => quarter.OnTime),
            Ghosts = trips.Where(trip => trip.Result is TripCheckResult.PossibleGhost or TripCheckResult.NoSignOfBus).Sum(trip => trip.Trips),
            UnclearTrips = trips.Where(trip => trip.Result == TripCheckResult.Unclear).Sum(trip => trip.Trips),
            FirstQuarter = quarters.Count == 0 ? null : quarters[0].StartsAt,
            MedianDelays = FillGaps(quarters),
        };

    private static int?[] FillGaps(IReadOnlyList<QuarterRow> quarters)
    {
        if (quarters.Count == 0)
        {
            return [];
        }

        var first = quarters[0].StartsAt;
        var medians = new int?[(int)((quarters[^1].StartsAt - first) / Quarter) + 1];
        foreach (var quarter in quarters)
        {
            medians[(int)((quarter.StartsAt - first) / Quarter)] = quarter.MedianDelay;
        }

        return medians;
    }

    /// <summary>A live day has about a million positions, so the database does the counting.</summary>
    private static Task<List<QuarterRow>> QuartersAsync(GhostBusDb db, RunEntity run, CancellationToken ct)
    {
        var onTime = nameof(BusStatus.OnTime);
        return db.Database.SqlQuery<QuarterRow>(
            $"""
            SELECT "RouteId",
                date_bin('15 minutes', "RecordedAt", TIMESTAMPTZ '2000-01-01 00:00:00+00') AS "StartsAt",
                count(*)::int AS "Updates",
                count(*) FILTER (WHERE "Status" = {onTime})::int AS "OnTime",
                (percentile_disc(0.5) WITHIN GROUP (ORDER BY "DelaySeconds"))::int AS "MedianDelay"
            FROM "BusPositions"
            WHERE "RunId" = {run.Id} AND "RecordedAt" >= {run.VisibleFrom} AND "DelaySeconds" IS NOT NULL AND "RouteId" IS NOT NULL
            GROUP BY "RouteId", "StartsAt"
            ORDER BY "RouteId", "StartsAt"
            """).ToListAsync(ct);
    }

    private static Task<List<TripRow>> TripResultsAsync(GhostBusDb db, RunEntity run, CancellationToken ct) =>
        db.TripStatuses.AsNoTracking()
            .Where(trip => trip.RunId == run.Id && trip.At >= run.VisibleFrom)
            .GroupBy(trip => new { trip.RouteId, trip.Result })
            .Select(group => new TripRow(group.Key.RouteId, group.Key.Result, group.Count()))
            .ToListAsync(ct);

    private sealed record QuarterRow(string RouteId, DateTimeOffset StartsAt, int Updates, int OnTime, int MedianDelay);

    private sealed record TripRow(string RouteId, TripCheckResult Result, int Trips);
}
