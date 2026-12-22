using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Tracking;

public class TripMatcherTests
{
    private static readonly TripPlan Trip1 = Trip("t1", "2026-12-09", ("08:00:00", 0), ("08:30:00", 5000));
    private static readonly TripPlan Trip2 = Trip("t2", "2026-12-09", ("08:40:00", 0), ("09:10:00", 5000));
    private static readonly DateTimeOffset Ten = Utc("2026-12-09T08:10Z");

    private readonly TripMatcher _matcher = new(new InMemoryTimetable([Trip1, Trip2]), new TrackingOptions());

    [Fact]
    public void Trip_id_in_the_timetable_is_matched() => Assert.Same(Trip1, Match("t1", minutes: 0, along: 1000));

    [Fact]
    public void Unknown_trip_id_is_not_matched() => Assert.Null(Match("unknown", minutes: 0, along: 1000));

    [Fact]
    public void Bus_that_never_had_a_trip_id_is_not_matched() => Assert.Null(Match(null, minutes: 0, along: 1000));

    [Theory]
    [InlineData(4.98, true)]
    [InlineData(5.0, true)]
    [InlineData(5.02, false)]
    public void Trip_is_kept_for_five_minutes_after_the_id_disappears(double minutes, bool kept)
    {
        Match("t1", minutes: 0, along: 1000);
        Match(null, minutes: 2, along: 1500); // Being kept does not restart the five minutes.

        Assert.Equal(kept, Match(null, minutes, along: 2000) is not null);
    }

    [Theory]
    [InlineData(4899, true)]
    [InlineData(4901, false)]
    public void Trip_is_not_kept_after_the_last_stop(double lastSeenAlong, bool kept)
    {
        Match("t1", minutes: 0, lastSeenAlong);

        Assert.Equal(kept, Match(null, minutes: 1, along: 4950) is not null);
    }

    [Fact]
    public void Bus_that_reaches_the_last_stop_without_an_id_is_then_released()
    {
        Match("t1", minutes: 0, along: 4000);

        Assert.Same(Trip1, Match(null, minutes: 1, along: 4950));
        Assert.Null(Match(null, minutes: 2, along: 4950));
    }

    [Fact]
    public void Changing_to_an_unknown_id_ends_the_previous_trip()
    {
        Match("t1", minutes: 0, along: 1000);

        Assert.Null(Match("unknown", minutes: 1, along: 1200));
        Assert.Null(Match(null, minutes: 2, along: 1400));
    }

    [Fact]
    public void Next_trip_replaces_the_previous_one()
    {
        Match("t1", minutes: 0, along: 4900);

        Assert.Same(Trip2, Match("t2", minutes: 20, along: 0));
        Assert.Same(Trip2, Match(null, minutes: 21, along: 100));
    }

    [Fact]
    public void Buses_are_remembered_separately()
    {
        Match("t1", minutes: 0, along: 1000);

        Assert.Null(Match(null, minutes: 1, along: 1000, bus: "another"));
    }

    private TripPlan? Match(string? tripId, double minutes, double along, string bus = "bus1") =>
        _matcher.Match(new RawPosition(bus, Trip1.Line.PointAt(along), null, Ten.AddMinutes(minutes), tripId, null));
}
