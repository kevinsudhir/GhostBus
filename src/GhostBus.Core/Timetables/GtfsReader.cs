using System.IO.Compression;
using GhostBus.Core.Geo;

namespace GhostBus.Core.Timetables;

/// <param name="Trips">Usable trips in start order, once for each day they run.</param>
/// <param name="SkippedTrips">Trips left out because their data was incomplete or impossible.</param>
public sealed record GtfsReadResult(IReadOnlyList<TripPlan> Trips, int SkippedTrips);

/// <summary>Reads bus timetables in GTFS format, a zip of CSV files.</summary>
public static class GtfsReader
{
    private readonly record struct StopTime(int Sequence, string StopId, string Arrival, string Departure);

    private readonly record struct Route(string Name, string OperatorId);

    /// <summary>Reads every trip that calls in the city on the given dates, including both end dates.</summary>
    public static GtfsReadResult Read(string zipPath, CityArea area, DateOnly from, DateOnly to)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var selected = GtfsSelection.FindTrips(archive, area, from, to);
        var stopTimes = ReadStopTimes(archive, selected);
        var stopIds = stopTimes.Values.SelectMany(times => times).Select(time => time.StopId).ToHashSet();
        var stops = GtfsStops.Read(archive, (id, _) => stopIds.Contains(id));
        var routes = ReadRoutes(archive);
        var shapes = ReadShapes(archive, selected.Values.Select(trip => trip.ShapeId).ToHashSet());

        var lines = new RouteLineCatalogue();
        var distances = new Dictionary<string, double[]>();
        var plans = new List<TripPlan>();
        var skipped = 0;
        foreach (var trip in selected.Values)
        {
            var times = stopTimes[trip.TripId];
            if (!routes.TryGetValue(trip.RouteId, out var route)
                || times.Count < 2
                || !times.TrueForAll(time => stops.ContainsKey(time.StopId)))
            {
                skipped++;
                continue;
            }

            var calls = times.ConvertAll(time => stops[time.StopId]);
            var hasShape = shapes.TryGetValue(trip.ShapeId, out var shape) && shape.Count >= 2;
            var (lineId, line) = lines.GetOrAdd(hasShape ? shape! : calls.ConvertAll(stop => stop.Location));

            var pattern = $"{lineId}|{string.Join('|', calls.Select(stop => stop.Id))}";
            if (!distances.TryGetValue(pattern, out var along))
            {
                distances[pattern] = along = hasShape ? DistancesAlong(line, calls) : [.. line.CumulativeMetres];
            }

            if (ResolveTimes(times, along) is not { } due)
            {
                skipped++;
                continue;
            }

            var headsign = trip.Headsign.Length > 0 ? trip.Headsign : calls[^1].Name;
            plans.AddRange(trip.Dates.Select(date => new TripPlan(
                new TripKey(trip.TripId, date), trip.RouteId, route.Name, route.OperatorId, trip.Direction, headsign,
                lineId, line,
                [.. calls.Select((stop, i) =>
                    new StopCall(stop.Id, stop.Name, stop.Location, ServiceTime.ToUtc(date, due[i]), along[i]))],
                StartsInCity: area.Contains(calls[0].Location))));
        }

        return new GtfsReadResult([.. plans.OrderBy(plan => plan.Start)], skipped);
    }

    /// <summary>Copies only what <see cref="Read"/> would use, so a city's timetable is small enough to share.</summary>
    public static void WriteTrimmed(string sourceZip, string targetZip, CityArea area, DateOnly from, DateOnly to) =>
        GtfsTrimmer.Write(sourceZip, targetZip, area, from, to);

    private static Dictionary<string, List<StopTime>> ReadStopTimes(ZipArchive archive, Dictionary<string, GtfsTrip> selected)
    {
        var found = selected.Keys.ToDictionary(tripId => tripId, _ => new List<StopTime>());
        var sharedIds = new Dictionary<string, string>(); // Keeps one copy of each repeated stop ID.

        using var table = GtfsTable.Open(archive, "stop_times.txt");
        var (tripId, stopId, sequence) = (table.Required("trip_id"), table.Required("stop_id"), table.Required("stop_sequence"));
        var (arrival, departure) = (table.Required("arrival_time"), table.Required("departure_time"));
        while (table.Read())
        {
            if (found.TryGetValue(table.Text(tripId), out var times))
            {
                var id = table.Text(stopId);
                if (!sharedIds.TryGetValue(id, out var shared))
                {
                    sharedIds[id] = shared = id;
                }

                times.Add(new StopTime(table.Integer(sequence), shared, table.Text(arrival), table.Text(departure)));
            }
        }

        foreach (var times in found.Values)
        {
            times.Sort((a, b) => a.Sequence.CompareTo(b.Sequence));
        }

        return found;
    }

    private static Dictionary<string, Route> ReadRoutes(ZipArchive archive)
    {
        var routes = new Dictionary<string, Route>();

        using var table = GtfsTable.Open(archive, "routes.txt");
        var (id, agency) = (table.Required("route_id"), table.Optional("agency_id"));
        var (shortName, longName) = (table.Optional("route_short_name"), table.Optional("route_long_name"));
        while (table.Read())
        {
            var name = table.Text(shortName) is { Length: > 0 } text ? text : table.Text(longName);
            routes[table.Text(id)] = new Route(name, table.Text(agency));
        }

        return routes;
    }

    private static Dictionary<string, List<GeoPoint>> ReadShapes(ZipArchive archive, HashSet<string> wanted)
    {
        var points = new Dictionary<string, List<(int Sequence, GeoPoint Point)>>();

        using var table = GtfsTable.OpenIfPresent(archive, "shapes.txt");
        if (table is not null)
        {
            var (id, sequence) = (table.Required("shape_id"), table.Required("shape_pt_sequence"));
            var (latitude, longitude) = (table.Required("shape_pt_lat"), table.Required("shape_pt_lon"));
            while (table.Read())
            {
                var shapeId = table.Text(id);
                if (wanted.Contains(shapeId) && table.Number(latitude) is { } lat && table.Number(longitude) is { } lon)
                {
                    if (!points.TryGetValue(shapeId, out var shape))
                    {
                        points[shapeId] = shape = [];
                    }

                    shape.Add((table.Integer(sequence), new GeoPoint(lat, lon)));
                }
            }
        }

        return points.ToDictionary(
            shape => shape.Key,
            shape => shape.Value.OrderBy(point => point.Sequence).Select(point => point.Point).ToList());
    }

    private static double[] DistancesAlong(RouteLine line, List<GtfsStop> stops)
    {
        var along = new double[stops.Count];
        double? previous = null;
        for (var i = 0; i < stops.Count; i++)
        {
            along[i] = Math.Max(previous ?? 0, line.Nearest(stops[i].Location, previous).AlongMetres);
            previous = along[i];
        }

        return along;
    }

    /// <summary>
    /// The time at every stop, estimating blanks from the distance between the timed stops around them.
    /// Returns null when a time is unreadable, an end stop has no time, or the bus would travel back in time.
    /// </summary>
    private static TimeSpan[]? ResolveTimes(List<StopTime> times, double[] along)
    {
        var due = new TimeSpan[times.Count];
        var lastTimed = 0;
        for (var i = 0; i < times.Count; i++)
        {
            var isEnd = i == 0 || i == times.Count - 1;
            var text = i == 0
                ? FirstWithText(times[i].Departure, times[i].Arrival)
                : FirstWithText(times[i].Arrival, times[i].Departure);
            if (text.Length == 0 && !isEnd)
            {
                continue;
            }

            if (!ServiceTime.TryParse(text, out due[i]) || due[i] < due[lastTimed])
            {
                return null;
            }

            for (var gap = lastTimed + 1; gap < i; gap++)
            {
                var distance = along[i] - along[lastTimed];
                var fraction = distance > 0 ? (along[gap] - along[lastTimed]) / distance : 0;
                due[gap] = due[lastTimed] + TimeSpan.FromSeconds(Math.Round((due[i] - due[lastTimed]).TotalSeconds * fraction));
            }

            lastTimed = i;
        }

        return due;
    }

    private static string FirstWithText(string preferred, string alternative) =>
        string.IsNullOrWhiteSpace(preferred) ? alternative.Trim() : preferred;
}
