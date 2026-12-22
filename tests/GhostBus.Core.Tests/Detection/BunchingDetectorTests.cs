using GhostBus.Core.Detection;
using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using static GhostBus.Core.Tests.Detection.TestBuses;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Detection;

public class BunchingDetectorTests
{
    private static readonly TripPlan First = Trip("t1", "2026-12-09", ("08:00:00", 0), ("08:40:00", 8000));
    private static readonly TripPlan TenMinutesLater = Trip("t2", "2026-12-09", ("08:10:00", 0), ("08:50:00", 8000));
    private static readonly DateTimeOffset Start = Utc("2026-12-09T08:20Z");

    private readonly BunchingDetector _detector = new(new TrackingOptions());

    [Fact]
    public void Buses_together_for_two_minutes_raise_one_alert()
    {
        Assert.Empty(Update(0, (First, 4000), (TenMinutesLater, 3800)));
        Assert.Empty(Update(119, (First, 4000), (TenMinutesLater, 3800)));

        var alert = Assert.Single(Update(120, (First, 4000), (TenMinutesLater, 3800)));

        Assert.Equal($"bunch:r49:0:bus1:bus2:{Start.ToUnixTimeSeconds()}", alert.Id);
        Assert.Equal((AlertKind.Bunching, AlertOutcome.Open, "2 buses together"), (alert.Kind, alert.Outcome, alert.Message));
        Assert.Equal(["bus1", "bus2"], alert.VehicleIds);
        Assert.Equal(First.Line.PointAt(3800), alert.Location); // The bus behind
        Assert.Equal(Start.AddSeconds(120), alert.RaisedAt);

        Assert.Empty(Update(140, (First, 4100), (TenMinutesLater, 3900)));
    }

    [Theory]
    [InlineData(4000, 3701, true)]
    [InlineData(4000, 3699, false)] // 301 m apart
    [InlineData(700, 499, false)] // Near the first stop
    [InlineData(7501, 7300, false)] // Near the last stop
    public void Depends_on_distance_and_on_being_away_from_the_ends(double ahead, double behind, bool expected) =>
        AssertBunched(expected, (First, ahead), (TenMinutesLater, behind));

    [Fact]
    public void Buses_planned_close_together_are_not_bunched() => AssertBunched(false,
        (First, 4000), (Trip("t3", "2026-12-09", ("08:04:00", 0), ("08:44:00", 8000)), 3900));

    [Fact]
    public void Opposite_directions_and_other_routes_are_not_bunched()
    {
        AssertBunched(false, (First, 4000), (TenMinutesLater with { Direction = 1 }, 3900));
        AssertBunched(false, (First, 4000), (TenMinutesLater with { RouteId = "other" }, 3900));
    }

    [Fact]
    public void Buses_passing_on_a_street_used_twice_are_not_bunched()
    {
        // Both are at the same place, but one is going out and the other is coming back.
        var line = new RouteLine([new GeoPoint(53.80, -1.55), new GeoPoint(53.85, -1.55), new GeoPoint(53.80, -1.55)]);

        AssertBunched(false, (First with { Line = line }, 4000), (TenMinutesLater with { Line = line }, line.LengthMetres - 4000));
    }

    [Fact]
    public void Buses_on_different_versions_of_a_route_can_bunch()
    {
        // This version starts 1,112 m further back, so the same street is a different distance along.
        var longer = Trip("t2", "2026-12-09", ("08:10:00", 0), ("08:50:00", 9112)) with
        {
            LineId = "line2",
            Line = new RouteLine([new GeoPoint(53.79, -1.55), new GeoPoint(53.90, -1.55)]),
        };

        AssertBunched(true, (First, 4000), (longer, 4912));
        AssertBunched(false, (First, 4000), (longer, 4000));
    }

    [Fact]
    public void Bunching_closes_when_the_buses_have_been_apart_for_a_minute()
    {
        Update(0, (First, 4000), (TenMinutesLater, 3800));
        Update(120, (First, 4000), (TenMinutesLater, 3800));

        Assert.Empty(Update(140, (First, 4600), (TenMinutesLater, 3800)));
        var closed = Assert.Single(Update(200, (First, 5000), (TenMinutesLater, 3900)));

        Assert.Equal((AlertOutcome.Resolved, Start.AddSeconds(200)), (closed.Outcome, closed.ClosedAt));
    }

    [Fact]
    public void Brief_gap_between_position_reports_does_not_restart_the_clock()
    {
        Update(0, (First, 4000), (TenMinutesLater, 3800));
        Update(40, (First, 4400), (TenMinutesLater, 3800)); // Only the front bus has reported.

        Assert.Single(Update(120, (First, 4400), (TenMinutesLater, 4200)));
    }

    [Fact]
    public void Bunching_closes_when_one_bus_disappears()
    {
        Update(0, (First, 4000), (TenMinutesLater, 3800));
        Update(120, (First, 4000), (TenMinutesLater, 3800));

        Assert.Equal(AlertOutcome.Resolved, Assert.Single(Update(180, (First, 4000))).Outcome);
    }

    private static void AssertBunched(bool expected, params (TripPlan Trip, double Along)[] buses)
    {
        var detector = new BunchingDetector(new TrackingOptions());
        detector.Update(Buses(0, buses), Start);

        Assert.Equal(expected, detector.Update(Buses(120, buses), Start.AddSeconds(120)).Count == 1);
    }

    private IReadOnlyList<Alert> Update(int seconds, params (TripPlan Trip, double Along)[] buses) =>
        _detector.Update(Buses(seconds, buses), Start.AddSeconds(seconds));

    private static BusState[] Buses(int seconds, (TripPlan Trip, double Along)[] buses) =>
        [.. buses.Select((bus, index) => OnTrip($"bus{index + 1}", bus.Trip, bus.Along, Start.AddSeconds(seconds)))];
}
