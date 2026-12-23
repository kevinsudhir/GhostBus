using GhostBus.Core.Detection;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;
using GhostBus.Web.Live;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.History;

internal static class ReplayEndpoints
{
    private static readonly TimeSpan LongestPart = TimeSpan.FromMinutes(5);

    public static void MapReplayEndpoints(this RouteGroupBuilder api)
    {
        var replay = api.MapGroup("/replay");
        replay.MapGet("/runs", GetRunsAsync).WithSummary("Finished days that can be watched again, newest first.");
        replay.MapGet("/{runId:guid}/alerts", GetAlertsAsync).WithSummary("Every alert in a replay, in the order they were raised.");
        replay.MapGet("/{runId:guid}/positions", GetPositionsAsync)
            .WithSummary("Where every bus was during up to five minutes, starting with its last position before then.");
    }

    private static async Task<Ok<ReplayRunDto[]>> GetRunsAsync(GhostBusDb db, CancellationToken ct)
    {
        var runs = await Finished(db)
            .OrderByDescending(run => run.ServiceDate).ThenByDescending(run => run.StartedAt)
            .Select(run => new
            {
                run.Id,
                run.ServiceDate,
                run.VisibleFrom,
                End = db.FeedSnapshots.Where(snapshot => snapshot.RunId == run.Id).Max(snapshot => (DateTimeOffset?)snapshot.TakenAt),
            })
            .ToListAsync(ct);

        return TypedResults.Ok(runs
            .Where(run => run.End > run.VisibleFrom)
            .Select(run => new ReplayRunDto(
                run.Id, run.ServiceDate, run.VisibleFrom.ToUnixTimeSeconds(), run.End!.Value.ToUnixTimeSeconds()))
            .ToArray());
    }

    private static async Task<Results<Ok<AlertDto[]>, NotFound>> GetAlertsAsync(Guid runId, GhostBusDb db, CancellationToken ct)
    {
        if (await FindAsync(db, runId, ct) is not { TimetableVersionId: { } versionId } run)
        {
            return TypedResults.NotFound();
        }

        var alerts = await db.Alerts.AsNoTracking()
            .Where(alert => alert.RunId == runId && (alert.ClosedAt == null || alert.ClosedAt > run.VisibleFrom))
            .OrderBy(alert => alert.RaisedAt).ThenBy(alert => alert.AlertId)
            .ToListAsync(ct);
        var schedules = await LoadGhostSchedulesAsync(db, versionId, alerts, ct);

        return TypedResults.Ok(alerts.Select(alert => alert.ToDto(schedules.GetValueOrDefault(alert.AlertId))).ToArray());
    }

    private static async Task<Results<Ok<ReplaySeriesDto[]>, NotFound, ProblemHttpResult>> GetPositionsAsync(
        Guid runId, long from, long to, GhostBusDb db, TrackingOptions options, HttpResponse response, CancellationToken ct)
    {
        if (await FindAsync(db, runId, ct) is not { TimetableVersionId: { } versionId } run)
        {
            return TypedResults.NotFound();
        }

        // Times far outside the run are refused before the subtraction, which they could overflow.
        var (earliest, latest) = (run.VisibleFrom.AddDays(-1).ToUnixTimeSeconds(), run.VisibleFrom.AddDays(2).ToUnixTimeSeconds());
        if (from < earliest || to > latest || to <= from || to - from > LongestPart.TotalSeconds)
        {
            return TypedResults.Problem("Ask for a part of this day that ends after it starts and lasts five minutes at most.", statusCode: 400);
        }

        var (start, end) = (DateTimeOffset.FromUnixTimeSeconds(from), DateTimeOffset.FromUnixTimeSeconds(to));
        var oldest = start - options.RemoveAfter; // A bus that was silent for longer than this had left the map.
        var positions = await db.BusPositions.AsNoTracking()
            .Where(position => position.RunId == runId && position.RecordedAt >= oldest && position.RecordedAt < end)
            .OrderBy(position => position.VehicleId).ThenBy(position => position.RecordedAt)
            .ToListAsync(ct);
        var routeIds = positions.Select(position => position.RouteId).Distinct().ToList();
        var names = await db.Routes.AsNoTracking()
            .Where(route => route.VersionId == versionId && routeIds.Contains(route.RouteId))
            .ToDictionaryAsync(route => route.RouteId, route => route.Name, ct);

        response.Headers.CacheControl = "public, max-age=86400, immutable"; // A finished run never changes.
        return TypedResults.Ok(positions
            .GroupBy(position => position.VehicleId)
            .SelectMany(bus => SplitByLine(FromLastBefore(start, [.. bus])))
            .Select(part => new ReplaySeriesDto(
                part[0].VehicleId,
                part[0].RouteId is { } routeId ? names.GetValueOrDefault(routeId) : null,
                part[0].LineId,
                [.. part.Select(ToPoint)]))
            .ToArray());
    }

    private static IQueryable<RunEntity> Finished(GhostBusDb db) => db.Runs.AsNoTracking()
        .Where(run => run.CompletedAt != null && run.Kind != RunKind.DemoLoop && run.TimetableVersionId != null);

    private static Task<RunEntity?> FindAsync(GhostBusDb db, Guid runId, CancellationToken ct) =>
        Finished(db).SingleOrDefaultAsync(run => run.Id == runId, ct);

    /// <summary>Loads only the missing trips, because a whole timetable takes seconds and a lot of memory.</summary>
    private static async Task<Dictionary<string, GhostPathDto>> LoadGhostSchedulesAsync(
        GhostBusDb db, int versionId, IReadOnlyList<AlertEntity> alerts, CancellationToken ct)
    {
        var ghosts = alerts.Where(alert => alert is { Kind: AlertKind.PossibleGhost, TripId: not null, ServiceDate: not null }).ToList();
        var tripIds = ghosts.Select(ghost => ghost.TripId!).Distinct().ToList();
        var lines = await db.Trips.AsNoTracking()
            .Where(trip => trip.VersionId == versionId && tripIds.Contains(trip.TripId))
            .ToDictionaryAsync(trip => trip.TripId, trip => trip.LineId, ct);
        var calls = (await db.TripStops.AsNoTracking()
                .Where(stop => stop.VersionId == versionId && tripIds.Contains(stop.TripId))
                .OrderBy(stop => stop.Position)
                .ToListAsync(ct))
            .ToLookup(stop => stop.TripId);

        return ghosts.Where(ghost => lines.ContainsKey(ghost.TripId!)).ToDictionary(
            ghost => ghost.AlertId,
            ghost => calls[ghost.TripId!].ToGhostPath(lines[ghost.TripId!], ghost.ServiceDate!.Value));
    }

    private static List<BusPositionEntity> FromLastBefore(DateTimeOffset start, List<BusPositionEntity> bus) =>
        bus[Math.Max(0, bus.FindLastIndex(position => position.RecordedAt < start))..];

    private static List<List<BusPositionEntity>> SplitByLine(IEnumerable<BusPositionEntity> positions)
    {
        var parts = new List<List<BusPositionEntity>>();
        foreach (var position in positions)
        {
            if (parts.LastOrDefault()?[0] is not { } first || first.RouteId != position.RouteId || first.LineId != position.LineId)
            {
                parts.Add([]);
            }

            parts[^1].Add(position);
        }

        return parts;
    }

    private static object?[] ToPoint(BusPositionEntity position) =>
    [
        position.RecordedAt.ToUnixTimeSeconds(),
        Math.Round(position.Location.Y, 6),
        Math.Round(position.Location.X, 6),
        position.AlongMetres is { } along ? Math.Round(along, 1) : null,
        position.Status.ToName(),
    ];
}
