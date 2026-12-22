using GhostBus.Core.Geo;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.DataCheck;

namespace GhostBus.Web.Tests.DataCheck;

public class DataQualityTests
{
    private static readonly DateOnly Date = new(2026, 12, 9);
    private static readonly DateTimeOffset Eight = new(2026, 12, 9, 8, 0, 0, TimeSpan.Zero);

    private static readonly TripPlan[] Trips =
        [Trip("t1", Eight), Trip("t2", Eight.AddMinutes(1)), Trip("t3", Eight.AddMinutes(1), "op2")];

    [Fact]
    public void Measures_how_many_moving_buses_match_the_timetable()
    {
        var quality = Measure(minutes: 4,
            Bus("matched", "t1", speed: 5), Bus("no-id", null, speed: 5), Bus("unknown-id", "zzz", speed: 5),
            Bus("parked", null, speed: 0));

        Assert.Equal(3, quality.MovingBuses);
        Assert.Equal(1.0 / 3, quality.MatchedShare, tolerance: 0.001);
        Assert.Equal(1.0 / 3, quality.MissingTripIdShare, tolerance: 0.001);
        Assert.Equal(1.0 / 3, quality.UnknownTripIdShare, tolerance: 0.001);
    }

    [Fact]
    public void Repeated_reports_do_not_count_as_new_positions()
    {
        // Snapshots every 20 seconds, but the bus only reports a new position every 40.
        var quality = Measure(minutes: 4, seconds => Position("bus1", "t1", seconds / 40 * 40, speed: 5));

        Assert.Equal(40, quality.MedianSecondsBetweenPositions);
    }

    [Fact]
    public void Finds_ids_that_report_from_two_places()
    {
        var quality = Measure(minutes: 4, Bus("normal", "t1", speed: 5),
            seconds => Position("shared-id", null, seconds, speed: 0) with
            {
                Point = new GeoPoint(seconds % 40 == 0 ? 53.80 : 53.90, -1.55),
            });

        Assert.Equal(0.5, quality.SharedIdShare, tolerance: 0.001);
    }

    [Fact]
    public void Measures_due_trips_that_had_a_bus_overall_and_by_operator()
    {
        var quality = Measure(minutes: 20, Bus("matched", "t1", speed: 1));

        Assert.Equal(3, quality.DueTrips);
        Assert.Equal(1.0 / 3, quality.SeenTripShare, tolerance: 0.001);
        Assert.Equal([("op1", 2, 1), ("op2", 1, 0)],
            quality.Operators.Select(op => (op.OperatorId, op.DueTrips, op.SeenTrips)));
    }

    private static DataQuality Measure(int minutes, params Func<int, RawPosition>[] buses)
    {
        var snapshots = Enumerable.Range(0, (minutes * 3) + 1).Select(i => i * 20).Select(seconds =>
            new FeedSnapshot(Eight.AddSeconds(seconds), true, [.. buses.Select(bus => bus(seconds))])).ToList();
        return DataQuality.Measure(snapshots, new InMemoryTimetable(Trips));
    }

    private static Func<int, RawPosition> Bus(string id, string? tripId, double speed) =>
        seconds => Position(id, tripId, seconds, speed);

    private static RawPosition Position(string id, string? tripId, int seconds, double speed) =>
        new(id, new GeoPoint(53.80 + (seconds * speed / 111_195), -1.55), null, Eight.AddSeconds(seconds), tripId, Date);

    private static TripPlan Trip(string id, DateTimeOffset start, string operatorId = "op1")
    {
        var line = new RouteLine([new GeoPoint(53.80, -1.55), new GeoPoint(53.90, -1.55)]);
        return new TripPlan(new TripKey(id, Date), "r1", "1", operatorId, 0, "North", "line1", line,
        [
            new StopCall($"{id}-first", "First", line.PointAt(0), start, 0),
            new StopCall($"{id}-last", "Last", line.PointAt(9000), start.AddMinutes(30), 9000),
        ], StartsInCity: true);
    }
}
