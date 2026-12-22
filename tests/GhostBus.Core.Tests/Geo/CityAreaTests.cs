using GhostBus.Core.Geo;

namespace GhostBus.Core.Tests.Geo;

public class CityAreaTests
{
    private static readonly CityArea Leeds = new(53.73, -1.72, 53.90, -1.40);

    [Theory]
    [InlineData(53.80, -1.55, true)]
    [InlineData(53.73, -1.72, true)] // The edge counts as inside.
    [InlineData(53.90, -1.40, true)]
    [InlineData(53.72, -1.55, false)]
    [InlineData(53.91, -1.55, false)]
    [InlineData(53.80, -1.73, false)]
    [InlineData(53.80, -1.39, false)]
    public void Contains_points_within_the_box(double lat, double lon, bool expected) =>
        Assert.Equal(expected, Leeds.Contains(new GeoPoint(lat, lon)));
}
