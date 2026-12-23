using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;
using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace GhostBus.Web.Timetables;

public sealed record LoadedTimetable(int VersionId, ITimetable Timetable);

/// <summary>Keeps timetables in the database, so the application can restart without downloading one.</summary>
public sealed class TimetableStore(GhostBusDb db, TimeProvider time)
{
    private static readonly TimeSpan EarlierBy = TimeSpan.FromHours(3);
    private static readonly TimeSpan LaterBy = TimeSpan.FromHours(30);

    /// <summary>
    /// Imports a timetable and makes it the active one. If anything goes wrong, the previous timetable
    /// stays active.
    /// </summary>
    public async Task ImportAsync(string gtfsZip, CityArea area, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var plans = await Task.Run(() => GtfsReader.Read(gtfsZip, area, from, to).Trips, ct);
        if (plans.Count == 0)
        {
            throw new InvalidDataException("The timetable has no usable trips for this city and these dates.");
        }

        db.AllowBackgroundWork();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var version = new TimetableVersionEntity { ImportedAt = time.GetUtcNow(), FromDate = from, ToDate = to };
        db.Add(version);
        await db.SaveChangesAsync(ct);

        AddSharedParts(version.Id, plans);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var trips = plans.GroupBy(plan => plan.Key.TripId).ToList();
        await CopyTripsAsync(version.Id, trips, ct);

        // PostgreSQL checks that every stop time belongs to a trip. Until its statistics are refreshed it
        // believes the trips table is empty, and scans all of it for each of several hundred thousand rows.
        await db.Database.ExecuteSqlAsync($"ANALYZE \"Trips\"", ct);
        await CopyTripStopsAsync(version.Id, trips, ct);

        await db.TimetableVersions.Where(v => v.IsActive).ExecuteUpdateAsync(v => v.SetProperty(x => x.IsActive, false), ct);
        await db.TimetableVersions.Where(v => v.Id == version.Id).ExecuteUpdateAsync(v => v.SetProperty(x => x.IsActive, true), ct);
        await db.TimetableVersions
            .Where(v => !v.IsActive && !db.Runs.Any(run => run.TimetableVersionId == v.Id))
            .ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// Loads the active timetable for a day, with last night's services that are still running and the next
    /// morning's first ones. Whole extra days would take a lot of memory. Returns null when nothing has been imported.
    /// </summary>
    public async Task<LoadedTimetable?> LoadAsync(DateOnly serviceDate, CancellationToken ct)
    {
        var version = await db.TimetableVersions.AsNoTracking().SingleOrDefaultAsync(v => v.IsActive, ct);
        return version is null ? null : new LoadedTimetable(version.Id, await LoadVersionAsync(version.Id, serviceDate, ct));
    }

    /// <summary>Loads the timetable that a run used, which may no longer be the active one.</summary>
    public async Task<ITimetable> LoadVersionAsync(int versionId, DateOnly serviceDate, CancellationToken ct)
    {
        var routes = await db.Routes.AsNoTracking().Where(r => r.VersionId == versionId).ToDictionaryAsync(r => r.RouteId, ct);
        var stops = await db.Stops.AsNoTracking().Where(s => s.VersionId == versionId).ToDictionaryAsync(s => s.StopId, ct);
        var lines = (await db.RouteLines.AsNoTracking().Where(l => l.VersionId == versionId).ToListAsync(ct))
            .ToDictionary(line => line.LineId, line => line.Path.ToRouteLine());
        var calls = await LoadTripStopsAsync(versionId, ct);

        DateOnly[] wanted = [serviceDate.AddDays(-1), serviceDate, serviceDate.AddDays(1)];
        var (earliestEnd, latestStart) = (ServiceTime.ToUtc(serviceDate, -EarlierBy), ServiceTime.ToUtc(serviceDate, LaterBy));
        var plans = new List<TripPlan>();
        await foreach (var trip in db.Trips.AsNoTracking().Where(t => t.VersionId == versionId).AsAsyncEnumerable().WithCancellation(ct))
        {
            var route = routes[trip.RouteId];
            var (start, end) = (calls[trip.TripId][0].DueSeconds, calls[trip.TripId][^1].DueSeconds);
            var dates = trip.Dates.Intersect(wanted).Where(date =>
                ServiceTime.ToUtc(date, TimeSpan.FromSeconds(end)) >= earliestEnd
                && ServiceTime.ToUtc(date, TimeSpan.FromSeconds(start)) < latestStart);
            plans.AddRange(dates.Select(date => new TripPlan(
                new TripKey(trip.TripId, date), trip.RouteId, route.Name, route.OperatorId, trip.Direction, trip.Headsign,
                trip.LineId, lines[trip.LineId],
                [.. calls[trip.TripId].Select(call => ToStopCall(call, stops[call.StopId], date))],
                trip.StartsInCity)));
        }

        return new InMemoryTimetable(plans);
    }

    private async Task<Dictionary<string, List<TripStopEntity>>> LoadTripStopsAsync(int versionId, CancellationToken ct)
    {
        var calls = new Dictionary<string, List<TripStopEntity>>();
        var ordered = db.TripStops.AsNoTracking()
            .Where(stop => stop.VersionId == versionId)
            .OrderBy(stop => stop.TripId).ThenBy(stop => stop.Position);
        await foreach (var stop in ordered.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (!calls.TryGetValue(stop.TripId, out var trip))
            {
                calls[stop.TripId] = trip = [];
            }

            trip.Add(stop);
        }

        return calls;
    }

    private static StopCall ToStopCall(TripStopEntity call, StopEntity stop, DateOnly date) => new(
        stop.StopId, stop.Name, stop.Location.ToGeoPoint(),
        ServiceTime.ToUtc(date, TimeSpan.FromSeconds(call.DueSeconds)), call.AlongMetres);

    /// <summary>Routes, lines and stops are few enough to save in the ordinary way.</summary>
    private void AddSharedParts(int versionId, IReadOnlyList<TripPlan> plans)
    {
        db.AddRange(plans.DistinctBy(plan => plan.RouteId).Select(plan => new RouteEntity
        {
            VersionId = versionId,
            RouteId = plan.RouteId,
            Name = plan.RouteName,
            OperatorId = plan.OperatorId,
        }));
        db.AddRange(plans.DistinctBy(plan => plan.LineId).Select(plan => new RouteLineEntity
        {
            VersionId = versionId,
            LineId = plan.LineId,
            Path = plan.Line.ToLineString(),
        }));
        db.AddRange(plans.SelectMany(plan => plan.Stops).DistinctBy(stop => stop.StopId).Select(stop => new StopEntity
        {
            VersionId = versionId,
            StopId = stop.StopId,
            Name = stop.Name,
            Location = stop.Location.ToPoint(),
        }));
    }

    private async Task CopyTripsAsync(int versionId, List<IGrouping<string, TripPlan>> trips, CancellationToken ct)
    {
        await using var copy = await Connection.BeginBinaryImportAsync(
            """
            COPY "Trips" ("VersionId", "TripId", "RouteId", "LineId", "Direction", "Headsign", "StartsInCity", "Dates")
            FROM STDIN (FORMAT BINARY)
            """, ct);
        copy.Timeout = GhostBusDbSetup.BackgroundTimeout;
        foreach (var days in trips)
        {
            var trip = days.First();
            await copy.StartRowAsync(ct);
            await copy.WriteAsync(versionId, ct);
            await copy.WriteAsync(trip.Key.TripId, ct);
            await copy.WriteAsync(trip.RouteId, ct);
            await copy.WriteAsync(trip.LineId, ct);
            await copy.WriteAsync(trip.Direction, ct);
            await copy.WriteAsync(trip.Headsign, ct);
            await copy.WriteAsync(trip.StartsInCity, ct);
            await copy.WriteAsync(days.Select(day => day.Key.ServiceDate).ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Date, ct);
        }

        await copy.CompleteAsync(ct);
    }

    /// <summary>There are hundreds of thousands of these, so they use PostgreSQL's bulk copy.</summary>
    private async Task CopyTripStopsAsync(int versionId, List<IGrouping<string, TripPlan>> trips, CancellationToken ct)
    {
        await using var copy = await Connection.BeginBinaryImportAsync(
            """
            COPY "TripStops" ("VersionId", "TripId", "Position", "StopId", "DueSeconds", "AlongMetres")
            FROM STDIN (FORMAT BINARY)
            """, ct);
        copy.Timeout = GhostBusDbSetup.BackgroundTimeout;
        foreach (var trip in trips.Select(days => days.First()))
        {
            var startOfDay = ServiceTime.ToUtc(trip.Key.ServiceDate, TimeSpan.Zero);
            foreach (var (position, stop) in trip.Stops.Index())
            {
                await copy.StartRowAsync(ct);
                await copy.WriteAsync(versionId, ct);
                await copy.WriteAsync(trip.Key.TripId, ct);
                await copy.WriteAsync(position, ct);
                await copy.WriteAsync(stop.StopId, ct);
                await copy.WriteAsync((int)(stop.Due - startOfDay).TotalSeconds, ct);
                await copy.WriteAsync(stop.AlongMetres, ct);
            }
        }

        await copy.CompleteAsync(ct);
    }

    private NpgsqlConnection Connection => (NpgsqlConnection)db.Database.GetDbConnection();
}
