using System.Text.Json;
using GhostBus.Core.Detection;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests;

/// <summary>Runs the whole engine over a generated morning: two routes, with a bus every ten minutes on each.</summary>
public class CityTrackerTests
{
    private static readonly TripPlan[] Trips =
    [
        .. Enumerable.Range(0, 10).Select(i => Plan($"north-{i}", i)),
        .. Enumerable.Range(0, 10).Select(i => Plan($"south-{i}", i) with { RouteId = "r50", RouteName = "50", Direction = 1 }),

        // Already running when the recording starts. It comes from outside the city, so it is not checked.
        Trip("early", "2026-12-09", ("07:00:00", 0), ("10:30:00", 8000)) with { RouteId = "r1", RouteName = "1", StartsInCity = false },
    ];

    private static readonly DateTimeOffset From = Utc("2026-12-09T07:30Z");
    private static readonly DateTimeOffset To = Utc("2026-12-09T10:20Z");

    [Fact]
    public void Normal_morning_has_no_alerts()
    {
        var (tracker, updates) = Run(Record());

        Assert.Empty(updates.SelectMany(update => update.Alerts));
        Assert.Empty(tracker.OpenAlerts);
        var checks = updates.SelectMany(update => update.Checks).ToList();
        Assert.Equal(20, checks.Count);
        Assert.All(checks, check => Assert.Equal(TripCheckResult.Seen, check.Result));
    }

    [Fact]
    public void One_missing_trip_gives_exactly_one_ghost()
    {
        var alerts = AlertsFrom(Record(new TripScript("north-4", NeverRuns: true)));

        Assert.Equal([("ghost:2026-12-09:north-4", AlertOutcome.Open), ("ghost:2026-12-09:north-4", AlertOutcome.NoSignOfBus)],
            alerts.Select(alert => (alert.Id, alert.Outcome)));
    }

    [Fact]
    public void Trip_that_starts_thirteen_minutes_late_is_corrected()
    {
        var ghosts = AlertsFrom(Record(new TripScript("north-4", Delay: TimeSpan.FromMinutes(13))))
            .Where(alert => alert.Kind == AlertKind.PossibleGhost);

        Assert.Equal([AlertOutcome.Open, AlertOutcome.StartedLate], ghosts.Select(alert => alert.Outcome));
    }

    [Fact]
    public void Bus_without_a_trip_id_makes_its_trip_unclear_and_not_a_ghost()
    {
        var (_, updates) = Run(Record(new TripScript("north-4", HideTripId: true)));

        Assert.Empty(updates.SelectMany(update => update.Alerts));
        Assert.Equal(["north-4"], updates.SelectMany(update => update.Checks)
            .Where(check => check.Result == TripCheckResult.Unclear).Select(check => check.Trip.TripId));
    }

    [Fact]
    public void Two_bunched_trips_give_exactly_one_bunching_alert()
    {
        var alerts = AlertsFrom(Record(new TripScript("north-4", Delay: TimeSpan.FromMinutes(9.5))));

        Assert.Equal([AlertOutcome.Open, AlertOutcome.Resolved], alerts.Select(alert => alert.Outcome));
        Assert.All(alerts, alert => Assert.Equal(["bus-north-4", "bus-north-5"], alert.VehicleIds));
    }

    [Fact]
    public void Ten_minute_feed_outage_creates_no_ghosts()
    {
        var recording = Record().Select(snapshot => IsBetween(snapshot, "08:25", "08:35")
            ? snapshot with { Succeeded = false, Positions = [] }
            : snapshot);

        var (_, updates) = Run(recording);

        Assert.DoesNotContain(updates.SelectMany(update => update.Alerts), alert => alert.Kind == AlertKind.PossibleGhost);
        Assert.Contains(updates, update => update.Health.FeedPaused);
        Assert.False(updates[^1].Health.FeedPaused);
    }

    [Fact]
    public void Processing_the_same_recording_twice_gives_identical_alerts()
    {
        var recording = Record(
            new TripScript("north-4", NeverRuns: true),
            new TripScript("south-2", Delay: TimeSpan.FromMinutes(20)),
            new TripScript("south-6", Delay: TimeSpan.FromMinutes(9.5))).ToList();

        var first = AlertsFrom(recording);

        Assert.Equal(3, first.Select(alert => alert.Kind).Distinct().Count());
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(AlertsFrom(recording)));
    }

    [Fact]
    public void Repeated_or_out_of_order_snapshot_changes_nothing()
    {
        var recording = Record(new TripScript("north-1", NeverRuns: true)).TakeWhile(snapshot => snapshot.TakenAt <= At("08:20")).ToList();
        var (tracker, _) = Run(recording);

        foreach (var snapshot in new[] { recording[^1], recording[^10] })
        {
            var update = tracker.Process(snapshot);

            Assert.Empty(update.Changed);
            Assert.Empty(update.Removed);
            Assert.Empty(update.Alerts);
            Assert.Empty(update.Checks);
        }
    }

    [Fact]
    public void Silent_bus_is_removed_after_five_minutes()
    {
        // This bus finishes, and stops reporting, at 08:40.
        var (tracker, updates) = Run(Record().TakeWhile(snapshot => snapshot.TakenAt <= At("08:50")));

        var removal = Assert.Single(updates, update => update.Removed.Contains("bus-north-0"));
        Assert.Equal(At("08:45").AddSeconds(20), removal.At);
        Assert.DoesNotContain(tracker.Buses, bus => bus.VehicleId == "bus-north-0");
    }

    [Fact]
    public void Open_alerts_are_available_at_any_time()
    {
        var (tracker, _) = Run(Record(new TripScript("north-1", NeverRuns: true)).TakeWhile(snapshot => snapshot.TakenAt <= At("08:30")));

        Assert.Equal("ghost:2026-12-09:north-1", Assert.Single(tracker.OpenAlerts).Id);
    }

    [Fact]
    public void Overnight_timetable_change_keeps_running_trips()
    {
        // The new timetable describes the same journeys under new IDs, but buses still report the old ones.
        var renamed = new InMemoryTimetable(Trips.Select(trip => trip with { Key = trip.Key with { TripId = $"new-{trip.Key.TripId}" } }));
        var tracker = NewTracker();
        var updates = new List<CityUpdate>();
        foreach (var snapshot in Record())
        {
            if (snapshot.TakenAt == At("08:25"))
            {
                tracker.UseTimetable(renamed);
            }

            updates.Add(tracker.Process(snapshot));
        }

        Assert.Empty(updates.SelectMany(update => update.Alerts));
        Assert.DoesNotContain(updates.SelectMany(update => update.Changed), bus => bus.Status == BusStatus.NotMatched);
        Assert.Equal(20, updates.Sum(update => update.Checks.Count));
    }

    private static IEnumerable<FeedSnapshot> Record(params TripScript[] scripts) =>
        SyntheticRecording.Create(Trips, scripts, From, To, TimeSpan.FromSeconds(20));

    private static List<Alert> AlertsFrom(IEnumerable<FeedSnapshot> recording) =>
        [.. Run(recording).Updates.SelectMany(update => update.Alerts)];

    private static (CityTracker Tracker, List<CityUpdate> Updates) Run(IEnumerable<FeedSnapshot> recording)
    {
        var tracker = NewTracker();
        return (tracker, recording.Select(tracker.Process).ToList());
    }

    private static CityTracker NewTracker() => new(new InMemoryTimetable(Trips), new TrackingOptions());

    private static TripPlan Plan(string id, int index)
    {
        var start = new TimeSpan(8, index * 10, 0);
        return Trip(id, "2026-12-09", ($"{start:hh\\:mm\\:ss}", 0), ($"{start + TimeSpan.FromMinutes(40):hh\\:mm\\:ss}", 8000));
    }

    private static bool IsBetween(FeedSnapshot snapshot, string from, string to) =>
        snapshot.TakenAt >= At(from) && snapshot.TakenAt < At(to);

    private static DateTimeOffset At(string time) => Utc($"2026-12-09T{time}Z");
}
