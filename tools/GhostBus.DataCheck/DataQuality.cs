using GhostBus.Core.Geo;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;

namespace GhostBus.DataCheck;

internal sealed record OperatorQuality(string OperatorId, int DueTrips, int SeenTrips);

/// <summary>Measures whether a city's live data is good enough to detect late and missing buses.</summary>
internal sealed record DataQuality(
    int MovingBuses,
    double MatchedShare,
    double MissingTripIdShare,
    double UnknownTripIdShare,
    double MedianSecondsBetweenPositions,
    double SharedIdShare,
    int DueTrips,
    double SeenTripShare,
    IReadOnlyList<OperatorQuality> Operators)
{
    private const double MovingMetres = 100;
    private const double ImpossibleMetresPerSecond = 120 / 3.6;
    private const double IgnoredJumpMetres = 500;

    private static readonly TimeSpan MovingWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TimeToAppear = TimeSpan.FromMinutes(10);

    public static DataQuality Measure(IReadOnlyList<FeedSnapshot> snapshots, ITimetable timetable)
    {
        var buses = snapshots.SelectMany(snapshot => snapshot.Positions)
            .GroupBy(position => position.VehicleId)
            .Select(bus => bus.DistinctBy(position => position.RecordedAt).OrderBy(position => position.RecordedAt).ToList())
            .ToList();

        var moving = buses.Select(FindMoving).Where(positions => positions.Count > 0).ToList();
        var movingPositions = moving.SelectMany(positions => positions).ToList();
        var missing = movingPositions.Count(position => position.TripId is null);
        var matched = movingPositions.Count(position => FindTrip(timetable, position) is not null);

        var operators = MeasureDueTrips(snapshots, timetable, buses);
        var (due, seen) = (operators.Sum(op => op.DueTrips), operators.Sum(op => op.SeenTrips));

        return new DataQuality(
            moving.Count,
            Share(matched, movingPositions.Count),
            Share(missing, movingPositions.Count),
            Share(movingPositions.Count - missing - matched, movingPositions.Count),
            Median([.. moving.SelectMany(SecondsBetween)]),
            Share(buses.Count(IsInTwoPlaces), buses.Count),
            due,
            Share(seen, due),
            operators);
    }

    private static List<RawPosition> FindMoving(List<RawPosition> bus) =>
        [.. bus.Where((position, index) => bus.Take(index).Reverse()
            .TakeWhile(earlier => position.RecordedAt - earlier.RecordedAt <= MovingWindow)
            .Any(earlier => GeoMath.DistanceMetres(earlier.Point, position.Point) > MovingMetres))];

    private static IEnumerable<double> SecondsBetween(List<RawPosition> positions) =>
        positions.Zip(positions.Skip(1), (first, second) => (second.RecordedAt - first.RecordedAt).TotalSeconds);

    /// <summary>One wild GPS reading causes two jumps, so an ID is only counted after three.</summary>
    private static bool IsInTwoPlaces(List<RawPosition> bus) =>
        bus.Zip(bus.Skip(1)).Count(pair =>
        {
            var metres = GeoMath.DistanceMetres(pair.First.Point, pair.Second.Point);
            var seconds = (pair.Second.RecordedAt - pair.First.RecordedAt).TotalSeconds;
            return metres > IgnoredJumpMetres && metres / seconds > ImpossibleMetresPerSecond;
        }) >= 3;

    /// <summary>Of the trips that should have started during the recording, how many had a bus?</summary>
    private static List<OperatorQuality> MeasureDueTrips(
        IReadOnlyList<FeedSnapshot> snapshots, ITimetable timetable, List<List<RawPosition>> buses)
    {
        var seen = buses.SelectMany(bus => bus)
            .DistinctBy(position => (position.TripId, position.ServiceDate))
            .Select(position => FindTrip(timetable, position)?.JourneyKey)
            .ToHashSet();

        return [.. timetable.StartingBetween(snapshots[0].TakenAt, snapshots[^1].TakenAt - TimeToAppear)
            .Where(trip => trip.StartsInCity)
            .DistinctBy(trip => trip.JourneyKey)
            .GroupBy(trip => trip.OperatorId)
            .Select(trips => new OperatorQuality(trips.Key, trips.Count(), trips.Count(trip => seen.Contains(trip.JourneyKey))))
            .OrderByDescending(op => op.DueTrips)
            .ThenBy(op => op.OperatorId, StringComparer.Ordinal)];
    }

    private static TripPlan? FindTrip(ITimetable timetable, RawPosition position) =>
        position.TripId is null ? null : timetable.Find(position.TripId, position.ServiceDate, position.RecordedAt);

    private static double Share(int part, int whole) => whole == 0 ? 0 : (double)part / whole;

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values.Length == 0 ? 0 : values[values.Length / 2];
    }
}
