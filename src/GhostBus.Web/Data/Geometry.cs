using GhostBus.Core.Geo;
using NetTopologySuite.Geometries;

namespace GhostBus.Web.Data;

/// <summary>Converts between the tracker's points and the database's, which put longitude first.</summary>
internal static class Geometry
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), GhostBusDb.Wgs84);

    public static Point ToPoint(this GeoPoint point) => Factory.CreatePoint(ToCoordinate(point));

    public static LineString ToLineString(this RouteLine line) => Factory.CreateLineString([.. line.Points.Select(ToCoordinate)]);

    public static GeoPoint ToGeoPoint(this Point point) => new(point.Y, point.X);

    public static RouteLine ToRouteLine(this LineString path) =>
        new([.. path.Coordinates.Select(coordinate => new GeoPoint(coordinate.Y, coordinate.X))]);

    private static Coordinate ToCoordinate(GeoPoint point) => new(point.Lon, point.Lat);
}
