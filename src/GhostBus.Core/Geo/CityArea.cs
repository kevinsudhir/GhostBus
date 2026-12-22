namespace GhostBus.Core.Geo;

/// <summary>The box on the map that counts as the city. Its edges are inside.</summary>
public readonly record struct CityArea(double MinLat, double MinLon, double MaxLat, double MaxLon)
{
    public bool Contains(GeoPoint point) =>
        point.Lat >= MinLat && point.Lat <= MaxLat && point.Lon >= MinLon && point.Lon <= MaxLon;
}
