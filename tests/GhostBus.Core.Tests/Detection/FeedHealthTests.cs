using GhostBus.Core.Detection;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using static GhostBus.Core.Tests.Detection.TestBuses;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Detection;

public class FeedHealthTests
{
    private static readonly TripPlan[] Busy = [At("a", "08:00"), At("b", "08:05"), At("c", "08:10"), At("d", "08:15")];

    [Fact]
    public void Feed_pauses_after_two_minutes_without_new_positions()
    {
        var health = Health(Busy);
        health.Update([Seen(Busy[0])], Time("08:00:00"));

        Assert.False(health.Update([], Time("08:01:59")).FeedPaused);
        Assert.True(health.Update([], Time("08:02:00")).FeedPaused);
        Assert.False(health.Update([Seen(Busy[0])], Time("08:02:20")).FeedPaused);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)] // Exactly half is enough.
    public void Operator_pauses_when_under_half_its_due_trips_are_matched(int matched, bool paused)
    {
        var health = Health(Busy);
        health.Update([.. Busy.Take(matched).Select(Seen)], Time("08:16:00"));

        Assert.Equal(paused, health.Update([], Time("08:25:00")).PausedOperators.Contains("op1"));
    }

    [Fact]
    public void Trips_that_have_not_had_time_to_appear_do_not_count()
    {
        var health = Health(Busy);
        health.Update([Seen(Busy[0]), Seen(Busy[1])], Time("08:16:00"));

        // Only the first three are at least ten minutes past their start.
        Assert.Empty(health.Update([], Time("08:24:59")).PausedOperators);
    }

    [Fact]
    public void Operator_resumes_when_matching_recovers()
    {
        var health = Health(Busy);
        Assert.Contains("op1", health.Update([Seen(Busy[0])], Time("08:25:00")).PausedOperators);

        Assert.Empty(health.Update([Seen(Busy[1])], Time("08:26:00")).PausedOperators);
    }

    [Fact]
    public void Small_operator_stays_paused_until_one_of_its_trips_has_been_matched_that_day()
    {
        var (early, later) = (At("early", "07:00"), At("later", "09:00"));

        Assert.Contains("op1", Health(early, later).Update([], Time("09:10:00")).PausedOperators);

        var health = Health(early, later);
        health.Update([Seen(early)], Time("07:05:00"));
        Assert.Empty(health.Update([], Time("09:10:00")).PausedOperators);
    }

    [Fact]
    public void One_operator_does_not_affect_another()
    {
        var other = Busy.Select(trip => trip with { OperatorId = "op2" }).ToArray();
        var health = Health([.. Busy, .. other]);

        var state = health.Update([.. other.Select(Seen)], Time("08:25:00"));

        Assert.Equal(["op1"], state.PausedOperators);
    }

    [Fact]
    public void Journeys_listed_twice_count_once()
    {
        var copies = Busy.Select(trip => trip with { Key = trip.Key with { TripId = $"{trip.Key.TripId}-copy" } });
        var health = Health([.. Busy, .. copies]);

        Assert.Empty(health.Update([Seen(Busy[0]), Seen(Busy[1])], Time("08:25:00")).PausedOperators);
    }

    private static FeedHealth Health(params TripPlan[] trips) => new(new InMemoryTimetable(trips), new TrackingOptions());

    private static TripPlan At(string id, string start) =>
        Trip(id, "2026-12-09", ($"{start}:00", 0), ("10:30:00", 8000));

    private static BusState Seen(TripPlan trip) => OnTrip($"bus-{trip.Key.TripId}", trip, 500, trip.Start.AddMinutes(1));

    private static DateTimeOffset Time(string time) => Utc($"2026-12-09T{time}Z");
}
