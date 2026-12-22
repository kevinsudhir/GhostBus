using GhostBus.Core.Detection;
using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using static GhostBus.Core.Tests.Detection.TestBuses;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Detection;

/// <summary>Every test follows one trip, due from 08:00 to 08:40, with a snapshot every 20 seconds.</summary>
public class GhostDetectorTests
{
    private const double MetresPerSecond = 8;

    private static readonly TripPlan Due = Trip("due", "2026-12-09", ("08:00:00", 0), ("08:40:00", 8000));

    // Keeps the feed alive, so an empty street is not mistaken for missing data.
    private static readonly TripPlan Background = Trip("background", "2026-12-09", ("06:00:00", 0), ("12:00:00", 8000));

    private static readonly HealthState Healthy = new(FeedPaused: false, new HashSet<string>());

    private readonly List<Alert> _alerts = [];
    private readonly List<TripCheck> _checks = [];
    private GhostDetector _detector = Detector(Due);
    private DateTimeOffset _now = Time("07:40:00");

    [Fact]
    public void No_bus_ten_minutes_after_the_start_is_a_possible_ghost()
    {
        RunUntil("08:09:40");
        Assert.Empty(_alerts);
        Assert.Empty(_checks);

        RunUntil("08:10:00");

        var alert = Assert.Single(_alerts);
        Assert.Equal("ghost:2026-12-09:due", alert.Id);
        Assert.Equal((AlertKind.PossibleGhost, AlertOutcome.Open, "No sign of this bus"),
            (alert.Kind, alert.Outcome, alert.Message));
        Assert.Equal((Due.Key, Time("08:10:00")), (alert.Trip, alert.RaisedAt));
        Assert.Equal(Due.Line.PointAt(2000), alert.Location); // Where it should be by now
        Assert.Empty(alert.VehicleIds);
        AssertChecks(TripCheckResult.PossibleGhost);
    }

    [Theory]
    [InlineData("07:45:00", TripCheckResult.Seen)]
    [InlineData("08:09:40", TripCheckResult.Seen)]
    [InlineData("07:44:40", TripCheckResult.PossibleGhost)] // Too long before the start to count
    public void Matched_bus_counts_from_fifteen_minutes_before_the_start(string seenAt, TripCheckResult expected)
    {
        RunUntil("08:10:00", now => now == Time(seenAt) ? OnTrip("bus1", Due, 0, now) : null);

        AssertChecks(expected);
        Assert.Equal(expected == TripCheckResult.PossibleGhost, _alerts.Count == 1);
    }

    [Fact]
    public void Bus_that_appears_later_closes_the_alert_as_started_late()
    {
        RunUntil("08:20:00", now => now >= Time("08:14:00") ? OnTrip("bus1", Due, 0, now) : null);

        AssertChecks(TripCheckResult.PossibleGhost, TripCheckResult.StartedLate);
        Assert.Equal((AlertOutcome.StartedLate, Time("08:14:00")), (_alerts[^1].Outcome, _alerts[^1].ClosedAt));
    }

    [Fact]
    public void Unmatched_bus_that_followed_the_route_makes_the_trip_unclear()
    {
        RunUntil("08:30:00", now => Unmatched(now, from: "08:01:00", Forwards));

        AssertChecks(TripCheckResult.Unclear);
        Assert.Empty(_alerts);
    }

    [Fact]
    public void Unmatched_bus_that_follows_the_route_later_closes_the_alert_as_unclear()
    {
        RunUntil("08:30:00", now => Unmatched(now, from: "08:20:00", Forwards));

        AssertChecks(TripCheckResult.PossibleGhost, TripCheckResult.Unclear);
        Assert.Equal(AlertOutcome.Unclear, _alerts[^1].Outcome);
        Assert.InRange(_alerts[^1].ClosedAt!.Value, Time("08:21:00"), Time("08:21:40")); // After about 500 m
    }

    [Fact]
    public void Waiting_at_lights_with_wobbling_gps_still_counts_as_following()
    {
        RunUntil("08:10:00", now => Unmatched(now, from: "08:01:00", seconds =>
            Due.Line.PointAt(seconds < 40 ? seconds * MetresPerSecond : seconds < 120 ? 320 + (seconds % 40 / 2) : (seconds - 80) * MetresPerSecond)));

        AssertChecks(TripCheckResult.Unclear);
    }

    [Fact]
    public void Unmatched_bus_going_the_other_way_does_not_count() =>
        AssertStillGhost(seconds => Due.Line.PointAt(6000 - (seconds * MetresPerSecond)));

    [Fact]
    public void Unmatched_bus_crossing_the_route_does_not_count() =>
        AssertStillGhost(seconds => new GeoPoint(53.82, -1.56 + (seconds * 0.0001)));

    [Fact]
    public void Unmatched_bus_parked_on_the_route_does_not_count() => AssertStillGhost(_ => Due.Line.PointAt(100));

    [Fact]
    public void Unmatched_bus_on_a_parallel_street_does_not_count() =>
        AssertStillGhost(seconds => Forwards(seconds) with { Lon = -1.5485 }); // About 100 m away

    [Fact]
    public void Trip_that_should_have_finished_is_recorded_as_no_sign_of_bus()
    {
        RunUntil("09:00:00");

        AssertChecks(TripCheckResult.PossibleGhost, TripCheckResult.NoSignOfBus);
        Assert.Equal((AlertOutcome.NoSignOfBus, Time("08:40:00")), (_alerts[^1].Outcome, _alerts[^1].ClosedAt));
    }

    [Theory]
    [InlineData("07:45:00", 1)]
    [InlineData("07:45:20", 0)]
    public void Trip_is_only_checked_with_data_from_fifteen_minutes_before_it(string firstData, int checks)
    {
        _now = Time(firstData);

        RunUntil("08:30:00");

        Assert.Equal(checks, _checks.Count);
        Assert.Equal(checks, _alerts.Count);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "op1")]
    public void Paused_feed_or_operator_makes_the_trip_unclear(bool feedPaused, string? pausedOperator)
    {
        RunUntil("08:09:40");
        RunUntil("08:30:00", health: new HealthState(feedPaused, pausedOperator is null ? [] : new HashSet<string> { pausedOperator }));

        AssertChecks(TripCheckResult.Unclear);
        Assert.Empty(_alerts);
    }

    [Fact]
    public void Another_operator_being_paused_changes_nothing()
    {
        RunUntil("08:10:00", health: new HealthState(false, new HashSet<string> { "op2" }));

        AssertChecks(TripCheckResult.PossibleGhost);
    }

    [Fact]
    public void Trip_due_during_an_outage_is_unclear_even_after_data_returns()
    {
        RunUntil("08:01:00");
        _now = Time("08:06:00"); // Nothing at all arrives for five minutes, for example while the laptop sleeps.
        RunUntil("08:30:00");

        AssertChecks(TripCheckResult.Unclear);
        Assert.Empty(_alerts);
    }

    [Fact]
    public void Outage_before_the_trip_was_due_does_not_matter()
    {
        RunUntil("07:50:00");
        _now = Time("07:55:00");
        RunUntil("08:10:00");

        AssertChecks(TripCheckResult.PossibleGhost);
    }

    [Fact]
    public void Open_alert_becomes_unclear_when_its_operator_is_paused()
    {
        RunUntil("08:12:00");
        RunUntil("08:13:00", health: new HealthState(false, new HashSet<string> { "op1" }));

        AssertChecks(TripCheckResult.PossibleGhost, TripCheckResult.Unclear);
    }

    [Fact]
    public void Trip_that_starts_outside_the_city_is_never_checked()
    {
        _detector = Detector(Due with { StartsInCity = false });

        RunUntil("08:50:00");

        Assert.Empty(_checks);
    }

    [Fact]
    public void Journey_listed_twice_needs_only_one_bus()
    {
        var copy = Due with { Key = Due.Key with { TripId = "copy" } };
        _detector = Detector(Due, copy);

        RunUntil("08:50:00", now => now == Time("08:02:00") ? OnTrip("bus1", copy, 0, now) : null);

        AssertChecks(TripCheckResult.Seen);
    }

    [Fact]
    public void Journey_listed_twice_without_a_bus_gives_one_alert()
    {
        _detector = Detector(Due, Due with { Key = Due.Key with { TripId = "copy" } });

        RunUntil("08:10:00");

        Assert.Equal("ghost:2026-12-09:copy", Assert.Single(_alerts).Id); // Always the first ID in order
    }

    private void AssertStillGhost(Func<double, GeoPoint> path)
    {
        RunUntil("08:20:00", now => Unmatched(now, from: "08:01:00", path));

        AssertChecks(TripCheckResult.PossibleGhost);
    }

    private void AssertChecks(params TripCheckResult[] expected) => Assert.Equal(expected, _checks.Select(check => check.Result));

    private void RunUntil(string end, Func<DateTimeOffset, BusState?>? bus = null, HealthState? health = null)
    {
        for (; _now <= Time(end); _now = _now.AddSeconds(20))
        {
            BusState[] buses = [OnTrip("background", Background, 4000, _now), .. bus?.Invoke(_now) is { } extra ? [extra] : Array.Empty<BusState>()];
            var (alerts, checks) = _detector.Update(buses, health ?? Healthy, _now);
            _alerts.AddRange(alerts);
            _checks.AddRange(checks);
        }
    }

    private static BusState? Unmatched(DateTimeOffset now, string from, Func<double, GeoPoint> path) => now < Time(from)
        ? null
        : NotMatched(OnTrip("mystery", Due, 0, now)) with { Point = path((now - Time(from)).TotalSeconds) };

    private static GeoPoint Forwards(double seconds) => Due.Line.PointAt(seconds * MetresPerSecond);

    private static GhostDetector Detector(params TripPlan[] trips) => new(new InMemoryTimetable(trips), new TrackingOptions());

    private static DateTimeOffset Time(string time) => Utc($"2026-12-09T{time}Z");
}
