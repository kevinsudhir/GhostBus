using GhostBus.Core.Timetables;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Timetables;

public class InMemoryTimetableTests
{
    private static readonly DateOnly Ninth = new(2026, 12, 9);
    private static readonly DateOnly Tenth = new(2026, 12, 10);

    private static readonly InMemoryTimetable Overnight = new(
    [
        Trip("t1", "2026-12-09", ("23:50:00", 0), ("24:50:00", 2000)),
        Trip("t1", "2026-12-10", ("23:50:00", 0), ("24:50:00", 2000)),
    ]);

    [Fact]
    public void Service_date_selects_the_exact_trip()
    {
        var now = Utc("2026-12-10T00:30Z");

        Assert.Equal(new TripKey("t1", Tenth), Overnight.Find("t1", Tenth, now)?.Key);
        Assert.Null(Overnight.Find("t1", new DateOnly(2026, 12, 11), now));
    }

    [Fact]
    public void After_midnight_without_a_date_finds_yesterdays_service() =>
        Assert.Equal(new TripKey("t1", Ninth), Overnight.Find("t1", null, Utc("2026-12-10T00:30Z"))?.Key);

    [Theory] // 30 minutes before the start to 60 minutes after the end.
    [InlineData("2026-12-09T23:19:59Z", false)]
    [InlineData("2026-12-09T23:20:00Z", true)]
    [InlineData("2026-12-10T01:50:00Z", true)]
    [InlineData("2026-12-10T01:50:01Z", false)]
    public void Without_a_date_the_trip_must_be_running_around_now(string now, bool found) =>
        Assert.Equal(found, Overnight.Find("t1", null, Utc(now)) is not null);

    [Fact]
    public void Unknown_trip_is_not_found() =>
        Assert.Null(Overnight.Find("missing", null, Utc("2026-12-10T00:30Z")));

    [Fact]
    public void Lists_trips_by_start_time_including_the_first_moment_but_not_the_last()
    {
        var timetable = new InMemoryTimetable(
        [
            Trip("c", "2026-12-09", ("08:20:00", 0), ("08:40:00", 2000)),
            Trip("b", "2026-12-09", ("08:10:00", 0), ("08:30:00", 2000)),
            Trip("a", "2026-12-09", ("08:00:00", 0), ("08:20:00", 2000)),
            Trip("early", "2026-12-09", ("07:59:59", 0), ("08:20:00", 2000)),
        ]);

        var trips = timetable.StartingBetween(Utc("2026-12-09T08:00Z"), Utc("2026-12-09T08:20Z"));

        Assert.Equal(["a", "b"], trips.Select(trip => trip.Key.TripId));
    }

    [Fact]
    public void Empty_timetable_has_no_trips()
    {
        var timetable = new InMemoryTimetable([]);

        Assert.Empty(timetable.StartingBetween(Utc("2026-12-09T00:00Z"), Utc("2026-12-10T00:00Z")));
    }
}
