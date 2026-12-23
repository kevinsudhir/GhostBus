using GhostBus.Core.Geo;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Tracking;

public class DelayCalculatorTests
{
    private static readonly TripPlan Simple = Trip("t1", "2026-12-09", ("08:00:00", 0), ("08:10:00", 2000));

    // Out along a street and back again: 1,112 m each way.
    private static readonly TripPlan OutAndBack = Along(
        new RouteLine([new GeoPoint(53.80, -1.55), new GeoPoint(53.81, -1.55), new GeoPoint(53.80, -1.55)]),
        Trip("t2", "2026-12-09", ("08:00:00", 0), ("08:10:00", 1112), ("08:20:00", 2224)));

    // Comes back 80 m from where it set out.
    private static readonly TripPlan Circular = Along(
        new RouteLine([Metres(0, 0), Metres(0, 1000), Metres(80, 1000), Metres(80, 0)]),
        Trip("t4", "2026-12-09", ("08:00:00", 0), ("08:20:00", 2080)));

    private readonly DelayCalculator _calculator = new(new TrackingOptions());

    [Theory]
    [InlineData(-61, BusStatus.Early)]
    [InlineData(-60, BusStatus.OnTime)]
    [InlineData(300, BusStatus.OnTime)]
    [InlineData(301, BusStatus.Late)]
    [InlineData(900, BusStatus.Late)]
    [InlineData(901, BusStatus.VeryLate)]
    public void Status_limits(int seconds, BusStatus expected) =>
        Assert.Equal(expected, _calculator.StatusFor(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Bus_halfway_at_0812_when_due_0805_is_seven_minutes_late()
    {
        var bus = Calculate(Simple, "08:12:00", along: 1000);

        Assert.Equal(BusStatus.Late, bus.Status);
        Assert.Equal(7, bus.Delay!.Value.TotalMinutes, tolerance: 0.02);
        Assert.Equal(1000, bus.AlongMetres!.Value, tolerance: 1.0);
        Assert.Same(Simple, bus.Trip);
    }

    [Fact]
    public void Bus_without_a_trip_is_not_matched()
    {
        var bus = _calculator.Calculate(At("08:05:00", Simple.Line.PointAt(1000)), trip: null, previous: null);

        Assert.Equal((BusStatus.NotMatched, null, null, null), (bus.Status, bus.Trip, bus.AlongMetres, bus.Delay));
        Assert.Equal("bus1", bus.VehicleId);
    }

    [Theory]
    [InlineData("09:05:00", true)] // An hour late
    [InlineData("09:06:00", false)]
    [InlineData("07:35:00", true)] // Half an hour early
    [InlineData("07:34:00", false)]
    public void Bus_impossibly_far_from_its_timetable_is_not_matched(string time, bool isMatched)
    {
        var bus = Calculate(Simple, time, along: 1000);

        // Its tracker is probably still set to an earlier or later trip.
        Assert.Equal(isMatched, bus.Trip is not null);
        Assert.Equal(isMatched, bus.Delay is not null);
        Assert.Equal(isMatched, bus.Status != BusStatus.NotMatched);
    }

    [Theory]
    [InlineData("07:50:00", 90, BusStatus.OnTime, 0)] // Waiting at the first stop
    [InlineData("08:07:00", 0, BusStatus.Late, 7)] // Still there after it should have left
    public void Bus_at_the_first_stop_is_only_late_once_it_should_have_left(
        string time, double along, BusStatus status, double delayMinutes)
    {
        var bus = Calculate(Simple, time, along);

        Assert.Equal(status, bus.Status);
        Assert.Equal(delayMinutes, bus.Delay!.Value.TotalMinutes, tolerance: 0.02);
    }

    [Fact]
    public void Bus_that_leaves_before_its_time_is_early() =>
        Assert.Equal(BusStatus.Early, Calculate(Simple, "07:59:00", along: 400).Status);

    [Fact]
    public void Bus_resting_at_the_last_stop_does_not_become_late()
    {
        var arrived = Calculate(Simple, "08:12:00", along: 1950);
        var resting = Calculate(Simple, "08:40:00", along: 1960, arrived);

        Assert.Equal(BusStatus.OnTime, resting.Status);
        Assert.Equal(arrived.Delay, resting.Delay);
    }

    [Fact]
    public void Bus_that_drives_off_after_finishing_is_no_longer_on_that_trip()
    {
        var arrived = Calculate(Simple, "08:11:00", along: 1950, Calculate(Simple, "08:10:00", along: 1500));
        var resting = Calculate(Simple, "08:20:00", along: 1960, arrived);
        var drivingBack = Calculate(Simple, "08:30:00", along: 1000, resting);
        var later = Calculate(Simple, "08:31:00", along: 700, drivingBack);

        // Its tracker still names the finished trip, which would make it look 25 minutes late.
        Assert.Equal((BusStatus.OnTime, BusStatus.NotMatched, BusStatus.NotMatched), (resting.Status, drivingBack.Status, later.Status));
        Assert.Null(drivingBack.Trip);
    }

    [Fact]
    public void Bus_on_a_second_lap_of_a_circular_route_is_no_longer_on_the_first()
    {
        var arrived = _calculator.Calculate(At("08:19:00", Metres(80, 50)), Circular, _calculator.Calculate(At("08:18:00", Metres(80, 400)), Circular, null));
        var secondLap = _calculator.Calculate(At("08:35:00", Metres(0, 500)), Circular, arrived);

        Assert.Equal((BusStatus.OnTime, BusStatus.NotMatched), (arrived.Status, secondLap.Status));
    }

    [Fact]
    public void Bus_first_seen_leaving_a_circular_route_has_not_finished_it()
    {
        // Both times it is closest to the last part of the route, so it seems to be arriving.
        var leaving = _calculator.Calculate(At("08:00:10", Metres(130, 120)), Circular, previous: null);
        leaving = _calculator.Calculate(At("08:00:30", Metres(130, 50)), Circular, leaving);
        var onItsWay = _calculator.Calculate(At("08:02:00", Metres(0, 200)), Circular, leaving);

        Assert.Equal(BusStatus.OnTime, onItsWay.Status);
        Assert.Equal(200, onItsWay.AlongMetres!.Value, tolerance: 2.0);
    }

    [Fact]
    public void Bus_that_finished_a_trip_can_start_the_next_one()
    {
        var next = Trip("t9", "2026-12-09", ("08:30:00", 0), ("08:40:00", 2000));
        var arrived = Calculate(Simple, "08:11:00", along: 1950, Calculate(Simple, "08:10:00", along: 1500));
        var left = Calculate(Simple, "08:20:00", along: 1000, arrived);

        var started = Calculate(next, "08:31:00", along: 200, left);

        Assert.Equal((BusStatus.NotMatched, BusStatus.OnTime), (left.Status, started.Status));
    }

    [Theory]
    [InlineData("08:15:00", BusStatus.Late)]
    [InlineData("08:16:00", BusStatus.NotMatched)] // Probably parked, with its tracker still on
    [InlineData("09:02:00", BusStatus.NotMatched)]
    public void Bus_that_never_leaves_its_first_stop_is_not_called_very_late(string time, BusStatus expected)
    {
        foreach (var trip in new[] { Simple, Circular })
        {
            var waiting = _calculator.Calculate(At("07:59:00", trip.Stops[0].Location), trip, previous: null);

            Assert.Equal(expected, _calculator.Calculate(At(time, trip.Stops[0].Location), trip, waiting).Status);
            Assert.Equal(expected, _calculator.Calculate(At(time, trip.Stops[0].Location), trip, previous: null).Status);
        }
    }

    [Fact]
    public void Bus_that_leaves_its_first_stop_very_late_is_very_late()
    {
        var parked = Calculate(Simple, "08:20:00", along: 0);

        Assert.Equal((BusStatus.NotMatched, BusStatus.VeryLate), (parked.Status, Calculate(Simple, "08:22:00", along: 500, parked).Status));
    }

    [Fact]
    public void Bus_resting_after_a_circular_route_keeps_the_delay_it_arrived_with()
    {
        var arrived = _calculator.Calculate(At("08:19:00", Metres(80, 50)), Circular, _calculator.Calculate(At("08:18:00", Metres(80, 400)), Circular, null));
        var resting = _calculator.Calculate(At("08:40:00", Metres(80, 0)), Circular, arrived);

        Assert.Equal((BusStatus.OnTime, arrived.Delay), (resting.Status, resting.Delay));
    }

    [Theory]
    [InlineData(199, BusStatus.OnTime)]
    [InlineData(201, BusStatus.OffRoute)]
    public void Bus_far_from_the_line_is_off_route_with_no_delay(double offset, BusStatus expected)
    {
        var onLine = Simple.Line.PointAt(1000);
        var metresPerDegreeLon = 111_195 * Math.Cos(double.DegreesToRadians(onLine.Lat));

        var bus = _calculator.Calculate(
            At("08:05:00", onLine with { Lon = onLine.Lon + (offset / metresPerDegreeLon) }), Simple, previous: null);

        Assert.Equal(expected, bus.Status);
        Assert.Equal(expected == BusStatus.OffRoute, bus.Delay is null);
        Assert.Equal(expected == BusStatus.OffRoute, bus.AlongMetres is null);
    }

    [Fact]
    public void Bus_on_a_route_that_crosses_itself_does_not_jump()
    {
        BusState? bus = null;
        double[] travelled = [100, 400, 700, 1000, 1300, 1600, 1900, 2200];
        foreach (var (step, along) in travelled.Index())
        {
            bus = Calculate(OutAndBack, $"08:{step * 3:00}:00", along, bus);
            Assert.Equal(along, bus.AlongMetres!.Value, tolerance: 2.0);
        }
    }

    [Theory] // The same place is passed at 556 m, due 08:05, and at 1,668 m, due 08:15.
    [InlineData("08:06:00", 556)]
    [InlineData("08:16:00", 1668)]
    public void Bus_first_seen_mid_route_is_placed_where_the_timetable_expects(string time, double expectedAlong) =>
        Assert.Equal(expectedAlong, Calculate(OutAndBack, time, along: 556).AlongMetres!.Value, tolerance: 2.0);

    [Fact]
    public void Bus_waiting_to_start_a_circular_route_is_not_at_its_end()
    {
        var bus = _calculator.Calculate(At("07:55:00", Metres(75, 0)), Circular, previous: null);

        Assert.Equal((BusStatus.OnTime, 0, TimeSpan.Zero), (bus.Status, bus.AlongMetres, bus.Delay));
    }

    [Fact]
    public void Bus_leaving_a_circular_route_does_not_leap_to_its_end()
    {
        var waiting = _calculator.Calculate(At("08:00:00", Metres(0, 0)), Circular, previous: null);

        // GPS puts the departing bus nearer the return side.
        var leaving = _calculator.Calculate(At("08:00:20", Metres(70, 100)), Circular, waiting);

        Assert.Equal(100, leaving.AlongMetres!.Value, tolerance: 2.0);
    }

    [Fact]
    public void Bus_that_cannot_have_got_there_is_placed_afresh_using_the_timetable()
    {
        var wronglyPlaced = Calculate(OutAndBack, "08:01:00", along: 100);

        // Twenty seconds later it is 900 m away, where the route passes at 1,000 m and at 1,224 m, due 08:11.
        var bus = Calculate(OutAndBack, "08:01:20", along: 1000, wronglyPlaced);

        Assert.Equal(1000, bus.AlongMetres!.Value, tolerance: 2.0);
    }

    [Fact]
    public void Previous_progress_is_ignored_when_the_trip_changes()
    {
        var finished = Calculate(OutAndBack, "08:20:00", along: 2200);
        var next = OutAndBack with { Key = new TripKey("t3", OutAndBack.Key.ServiceDate) };

        // The new trip starts at the same place where the last one ended.
        Assert.Equal(24, Calculate(next, "08:00:00", along: 2200, finished).AlongMetres!.Value, tolerance: 2.0);
    }

    private BusState Calculate(TripPlan trip, string time, double along, BusState? previous = null) =>
        _calculator.Calculate(At(time, trip.Line.PointAt(along)), trip, previous);

    /// <summary>The same trip on another line, with its stops moved onto it.</summary>
    private static TripPlan Along(RouteLine line, TripPlan trip) => trip with
    {
        Line = line,
        Stops = [.. trip.Stops.Select(stop => stop with { Location = line.PointAt(stop.AlongMetres) })],
    };

    /// <summary>A point measured in metres east and north of the city centre.</summary>
    private static GeoPoint Metres(double east, double north) =>
        new(53.80 + (north / 111_195), -1.55 + (east / (111_195 * Math.Cos(double.DegreesToRadians(53.80)))));

    private static RawPosition At(string time, GeoPoint point) =>
        new("bus1", point, 90, Utc($"2026-12-09T{time}Z"), "t1", null);
}
