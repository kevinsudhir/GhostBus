namespace GhostBus.Core.Geo;

public static class GeoMath
{
    internal const double EarthRadiusMetres = 6_371_000;

    /// <summary>Straight-line distance over the ground, using the haversine formula.</summary>
    public static double DistanceMetres(GeoPoint a, GeoPoint b)
    {
        var latA = double.DegreesToRadians(a.Lat);
        var latB = double.DegreesToRadians(b.Lat);
        var sinHalfLat = Math.Sin((latB - latA) / 2);
        var sinHalfLon = Math.Sin(double.DegreesToRadians(b.Lon - a.Lon) / 2);
        var h = (sinHalfLat * sinHalfLat) + (Math.Cos(latA) * Math.Cos(latB) * sinHalfLon * sinHalfLon);

        return 2 * EarthRadiusMetres * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}
