using GhostBus.Core.Geo;

namespace GhostBus.Core.Tests.Geo;

public class RouteLineTests
{
    private static readonly GeoPoint A = new(53.80, -1.55);
    private static readonly GeoPoint B = new(53.81, -1.55);
    private static readonly GeoPoint Mid = new(53.805, -1.55);

    [Fact]
    public void Length_is_in_metres() =>
        Assert.Equal(1112, new RouteLine([A, B]).LengthMetres, tolerance: 1.0);

    [Fact]
    public void Cumulative_distance_starts_at_zero_and_ends_at_the_length()
    {
        var line = new RouteLine([A, Mid, B]);

        Assert.Equal(3, line.CumulativeMetres.Count);
        Assert.Equal(0, line.CumulativeMetres[0]);
        Assert.Equal(556, line.CumulativeMetres[1], tolerance: 1.0);
        Assert.Equal(line.LengthMetres, line.CumulativeMetres[2]);
    }

    [Fact]
    public void Line_needs_at_least_two_points() =>
        Assert.Throws<ArgumentException>(() => new RouteLine([A]));

    [Fact]
    public void Offset_measures_distance_from_the_line()
    {
        var match = new RouteLine([A, B]).Nearest(new GeoPoint(53.805, -1.547));

        Assert.Equal(556, match.AlongMetres, tolerance: 2.0);
        Assert.InRange(match.OffsetMetres, 190, 205);
    }

    [Theory]
    [InlineData(53.79, 0)]
    [InlineData(53.82, 1112)]
    public void Point_beyond_an_end_matches_that_end(double lat, double expectedAlong)
    {
        var match = new RouteLine([A, B]).Nearest(new GeoPoint(lat, -1.55));

        Assert.Equal(expectedAlong, match.AlongMetres, tolerance: 1.0);
        Assert.Equal(1112, match.OffsetMetres, tolerance: 1.0);
    }

    [Theory] // Out and back along the same street.
    [InlineData(null, 556)]
    [InlineData(300.0, 556)]
    [InlineData(1500.0, 1668)]
    public void Repeated_street_uses_the_point_that_continues_the_journey(double? previous, double expected) =>
        Assert.Equal(expected, new RouteLine([A, B, A]).Nearest(Mid, previous).AlongMetres, tolerance: 2.0);

    [Theory] // The turning point is at 1,112 m, so this place is passed at 924 m and again at 1,300 m.
    [InlineData(1000.0, 1300)] // 76 m back is too far for GPS noise, so the bus has turned round.
    [InlineData(960.0, 924)] // 36 m back is ordinary GPS noise.
    public void Bus_near_a_turning_point_moves_on_unless_it_only_wobbled(double previous, double expected)
    {
        var line = new RouteLine([A, B, A]);

        Assert.Equal(expected, line.Nearest(line.PointAt(1300), previous).AlongMetres, tolerance: 2.0);
    }

    [Theory] // Real route lines have a point every few metres.
    [InlineData(null)]
    [InlineData(500.0)]
    [InlineData(556.0)]
    public void Closely_spaced_points_do_not_pull_the_match_backwards(double? previous)
    {
        var points = Enumerable.Range(0, 101).Select(i => new GeoPoint(53.80 + (i * 0.0001), -1.55)).ToList();

        Assert.Equal(556, new RouteLine(points).Nearest(Mid, previous).AlongMetres, tolerance: 2.0);
    }

    [Fact]
    public void Bus_far_behind_its_last_progress_falls_back_to_the_closest_point() =>
        Assert.Equal(556, new RouteLine([A, B]).Nearest(Mid, previousAlong: 1100).AlongMetres, tolerance: 2.0);

    [Theory]
    [InlineData(-50, 53.80)]
    [InlineData(556, 53.805)]
    [InlineData(5000, 53.81)]
    public void Point_at_a_distance_is_kept_within_the_line(double along, double expectedLat)
    {
        var point = new RouteLine([A, B]).PointAt(along);

        Assert.Equal(expectedLat, point.Lat, tolerance: 0.00002);
        Assert.Equal(-1.55, point.Lon, tolerance: 0.00002);
    }

    [Fact]
    public void Repeated_points_are_harmless()
    {
        var line = new RouteLine([A, A, B, B]);

        Assert.Equal(556, line.Nearest(Mid).AlongMetres, tolerance: 2.0);
        Assert.Equal(53.80, line.PointAt(0).Lat, tolerance: 0.00002);
    }
}
