using GhostBus.Core.Timetables;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Timetables;

public class TripPlanTests
{
    private static readonly TripPlan Simple = Trip("t1", "2026-12-09", ("08:00:00", 0), ("08:10:00", 2000));

    // Buses often have several stops due in the same minute.
    private static readonly TripPlan SharedMinute =
        Trip("t2", "2026-12-09", ("08:00:00", 0), ("08:05:00", 1000), ("08:05:00", 1300), ("08:10:00", 2000));

    [Fact]
    public void Start_and_end_come_from_the_first_and_last_stops()
    {
        Assert.Equal(Utc("2026-12-09T08:00Z"), Simple.Start);
        Assert.Equal(Utc("2026-12-09T08:10Z"), Simple.End);
    }

    [Theory]
    [InlineData(-10, "2026-12-09T08:00Z")]
    [InlineData(1000, "2026-12-09T08:05Z")]
    [InlineData(2500, "2026-12-09T08:10Z")]
    public void Due_time_is_estimated_between_stops(double along, string expected) =>
        Assert.Equal(Utc(expected), Simple.DueAt(along));

    [Theory]
    [InlineData("2026-12-09T07:50Z", 0)]
    [InlineData("2026-12-09T08:05Z", 1000)]
    [InlineData("2026-12-09T09:00Z", 2000)]
    public void Planned_position_is_estimated_between_stops(string time, double expected) =>
        Assert.Equal(expected, Simple.AlongAt(Utc(time)), tolerance: 0.01);

    [Fact]
    public void Stops_sharing_a_minute_have_the_same_due_time() =>
        Assert.Equal(Utc("2026-12-09T08:05Z"), SharedMinute.DueAt(1150));

    [Fact]
    public void Planned_position_is_the_last_stop_due_in_a_shared_minute() =>
        Assert.Equal(1300, SharedMinute.AlongAt(Utc("2026-12-09T08:05Z")), tolerance: 0.01);

    [Fact]
    public void Trip_needs_at_least_two_stops() =>
        Assert.Throws<ArgumentException>(() => Trip("t1", "2026-12-09", ("08:00:00", 0)));

    [Fact]
    public void Same_journey_under_another_id_has_the_same_journey_key() =>
        Assert.Equal(Simple.JourneyKey, Trip("copy", "2026-12-09", ("08:00:00", 0), ("08:12:00", 2000)).JourneyKey);

    [Fact]
    public void Different_journeys_have_different_journey_keys()
    {
        TripPlan[] others =
        [
            Trip("t1", "2026-12-09", ("08:01:00", 0), ("08:10:00", 2000)),
            Trip("t1", "2026-12-10", ("08:00:00", 0), ("08:10:00", 2000)),
            Simple with { OperatorId = "op2" },
            Simple with { RouteName = "50" },
            Simple with { Direction = 1 },
            Simple with { Stops = [Simple.Stops[0] with { StopId = "elsewhere" }, Simple.Stops[1]] },
        ];

        Assert.DoesNotContain(Simple.JourneyKey, others.Select(trip => trip.JourneyKey));
    }
}
