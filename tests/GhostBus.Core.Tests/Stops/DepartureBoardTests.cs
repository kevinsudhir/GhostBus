using GhostBus.Core.Detection;
using GhostBus.Core.Stops;
using GhostBus.Core.Tests.Detection;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Stops;

public sealed class DepartureBoardTests
{
    private static readonly TripPlan Eight = At("eight", "08:00:00", "08:10:00", "08:20:00");
    private static readonly TripPlan Quarter = At("quarter", "08:15:00", "08:25:00", "08:35:00");

    [Fact]
    public void Without_a_bus_only_the_timetabled_time_is_known()
    {
        var departure = Assert.Single(Next("stop2", "2026-12-23T08:05Z", [Eight]));

        Assert.Equal((Utc("2026-12-23T08:10Z"), null, null), (departure.Due, departure.Expected, departure.Bus));
    }

    [Fact]
    public void A_late_bus_is_expected_late_and_stays_listed_until_it_passes()
    {
        var bus = TestBuses.OnTrip("bus1", Eight, along: 500, at: Utc("2026-12-23T08:12Z")); // Due here at 08:05

        var departure = Assert.Single(Next("stop2", "2026-12-23T08:12Z", [Eight], [bus]));

        Assert.Equal(Utc("2026-12-23T08:17Z"), departure.Expected);
        Assert.Equal("bus1", departure.Bus!.VehicleId);
    }

    [Fact]
    public void A_bus_that_has_passed_is_not_listed_even_if_it_was_early()
    {
        var bus = TestBuses.OnTrip("bus1", Eight, along: 1100, at: Utc("2026-12-23T08:08Z"));

        Assert.Empty(Next("stop2", "2026-12-23T08:08Z", [Eight], [bus]));
    }

    [Fact]
    public void A_bus_is_never_expected_in_the_past()
    {
        var bus = TestBuses.OnTrip("bus1", Eight, along: 990, at: Utc("2026-12-23T08:10Z"));
        var now = "2026-12-23T08:13Z"; // It has not reported for three minutes.

        Assert.Equal(Utc(now), Assert.Single(Next("stop2", now, [Eight], [bus])).Expected);
    }

    [Fact]
    public void A_bus_waiting_at_its_first_stop_is_not_expected_to_leave_early()
    {
        var bus = TestBuses.OnTrip("bus1", Eight, along: 0, at: Utc("2026-12-23T07:55Z"));

        Assert.Equal(Eight.Start, Assert.Single(Next("stop1", "2026-12-23T07:55Z", [Eight], [bus])).Expected);
    }

    [Fact]
    public void Departures_are_in_the_order_the_buses_are_expected()
    {
        var late = TestBuses.OnTrip("bus1", Eight, along: 0, at: Utc("2026-12-23T08:20Z"));

        Assert.Equal(["quarter", "eight"], Next("stop2", "2026-12-23T08:20Z", [Eight, Quarter], [late]).Select(d => d.Trip.Key.TripId));
    }

    [Fact]
    public void A_missing_bus_is_marked_until_it_is_due()
    {
        var ghost = GhostOf(Eight);

        Assert.Equal(ghost, Assert.Single(Next("stop2", "2026-12-23T08:10Z", [Eight], alerts: [ghost])).Ghost);
        Assert.Empty(Next("stop2", "2026-12-23T08:11Z", [Eight], alerts: [ghost]));
        Assert.Null(Assert.Single(Next("stop2", "2026-12-23T08:10Z", [Eight], alerts: [ghost.Close(AlertOutcome.Unclear, Eight.End)])).Ghost);
    }

    [Fact]
    public void A_bus_away_from_its_route_has_no_expected_time()
    {
        var bus = TestBuses.OffRoute(TestBuses.OnTrip("bus1", Eight, along: 500, at: Utc("2026-12-23T08:05Z")));

        var departure = Assert.Single(Next("stop2", "2026-12-23T08:05Z", [Eight], [bus]));

        Assert.Equal(("bus1", null), (departure.Bus!.VehicleId, departure.Expected));
    }

    [Fact]
    public void A_journey_listed_twice_is_shown_once_with_its_bus()
    {
        var copy = Eight with { Key = Eight.Key with { TripId = "copy" } };
        var bus = TestBuses.OnTrip("bus1", copy, along: 500, at: Utc("2026-12-23T08:05Z"));

        Assert.Equal("bus1", Assert.Single(Next("stop2", "2026-12-23T08:05Z", [Eight, copy], [bus])).Bus!.VehicleId);
    }

    [Fact]
    public void A_loop_that_calls_twice_is_listed_twice()
    {
        var trip = Trip("loop", "2026-12-23", ("08:00:00", 0), ("08:10:00", 1000), ("08:20:00", 2000), ("08:30:00", 3000));
        var loop = trip with { Stops = [trip.Stops[0], trip.Stops[1], trip.Stops[2] with { StopId = "stop2" }, trip.Stops[3]] };

        Assert.Equal([10, 20], Next("stop2", "2026-12-23T08:00Z", [loop]).Select(d => d.Due.Minute));
    }

    [Fact]
    public void Only_the_next_hour_is_listed_and_not_where_a_trip_ends()
    {
        var later = At("later", "09:00:00", "09:10:00", "09:20:00");

        Assert.Empty(Next("stop2", "2026-12-23T08:09Z", [later]));
        Assert.Single(Next("stop2", "2026-12-23T08:10Z", [later]));
        Assert.Empty(Next("stop3", "2026-12-23T08:05Z", [Eight]));
    }

    [Fact]
    public void Only_as_many_as_asked_for_are_listed() =>
        Assert.Equal("eight", Assert.Single(Next("stop2", "2026-12-23T08:05Z", [Eight, Quarter], limit: 1)).Trip.Key.TripId);

    private static IReadOnlyList<Departure> Next(
        string stopId, string now, TripPlan[] trips, BusState[]? buses = null, Alert[]? alerts = null, int limit = 10) =>
        DepartureBoard.Next(new InMemoryTimetable(trips), stopId, buses ?? [], alerts ?? [], Utc(now), limit);

    /// <summary>Stops are a kilometre apart.</summary>
    private static TripPlan At(string tripId, string first, string second, string third) =>
        Trip(tripId, "2026-12-23", (first, 0), (second, 1000), (third, 2000));

    private static Alert GhostOf(TripPlan trip) => new($"ghost:{trip.Key.TripId}", AlertKind.PossibleGhost, trip.RouteId, trip.RouteName,
        "No sign of this bus", trip.Stops[0].Location, trip.Start.AddMinutes(10), null, AlertOutcome.Open, trip.Key, []);
}
