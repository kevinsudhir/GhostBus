using GhostBus.Core.Geo;
using GhostBus.Core.Recording;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Tests.Tracking;

public class PositionFilterTests
{
    private const double MetresPerDegree = 111_195;
    private static readonly DateTimeOffset Eight = new(2026, 12, 9, 8, 0, 0, TimeSpan.Zero);

    private readonly PositionFilter _filter = new(new TrackingOptions());

    [Fact]
    public void Normal_position_is_accepted() => Assert.Equal(FilterResult.Accepted, Check(seconds: 0));

    [Fact]
    public void Same_bus_and_timestamp_twice_counts_once()
    {
        Check(seconds: 0);

        Assert.Equal(FilterResult.Duplicate, Check(seconds: 0));
        Assert.Equal(FilterResult.Accepted, Check(seconds: 0, bus: "another"));
    }

    [Fact]
    public void Older_report_arriving_late_is_ignored()
    {
        Check(seconds: 20);

        Assert.Equal(FilterResult.Duplicate, Check(seconds: 10));
    }

    [Fact]
    public void Position_outside_the_city_is_rejected() =>
        Assert.Equal(FilterResult.OutsideCity, Check(seconds: 0, metresNorth: 50_000));

    [Theory]
    [InlineData(300, FilterResult.Accepted)]
    [InlineData(301, FilterResult.TooOld)]
    [InlineData(-60, FilterResult.Accepted)]
    [InlineData(-61, FilterResult.InFuture)]
    public void Report_must_be_recent(int ageSeconds, FilterResult expected) =>
        Assert.Equal(expected, _filter.Check(Position("bus1", 0, 0), Eight.AddSeconds(ageSeconds)));

    [Theory]
    [InlineData(200, FilterResult.Accepted)]
    [InlineData(5000, FilterResult.ImpossibleJump)]
    public void Bus_cannot_travel_faster_than_the_limit(double metres, FilterResult expected)
    {
        Check(seconds: 0);

        Assert.Equal(expected, Check(seconds: 20, metresNorth: metres));
    }

    [Fact]
    public void One_wild_reading_does_not_affect_the_next_good_one()
    {
        Check(seconds: 0);
        Check(seconds: 20, metresNorth: 5000);

        Assert.Equal(FilterResult.Accepted, Check(seconds: 40, metresNorth: 200));
    }

    [Fact]
    public void Bus_that_really_moved_is_accepted_again_once_enough_time_has_passed()
    {
        Check(seconds: 0);

        Assert.Equal(FilterResult.ImpossibleJump, Check(seconds: 140, metresNorth: 5000));
        Assert.Equal(FilterResult.Accepted, Check(seconds: 160, metresNorth: 5000));
    }

    private FilterResult Check(int seconds, double metresNorth = 0, string bus = "bus1") =>
        _filter.Check(Position(bus, seconds, metresNorth), Eight.AddSeconds(seconds));

    private static RawPosition Position(string bus, int seconds, double metresNorth) =>
        new(bus, new GeoPoint(53.80 + (metresNorth / MetresPerDegree), -1.55), null, Eight.AddSeconds(seconds), null, null);
}
