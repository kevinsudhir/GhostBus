using System.Text.Json;
using GhostBus.Core.Detection;
using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Web.Live;

internal static class DtoMapping
{
    public static BusDto ToDto(this BusState bus) => new(
        bus.VehicleId, bus.Point.Lat, bus.Point.Lon, bus.Bearing, bus.RecordedAt.ToUnixTimeSeconds(),
        bus.Trip?.RouteId, bus.Trip?.RouteName, Name(bus.Status), (int?)bus.Delay?.TotalSeconds, bus.AlongMetres, bus.Trip?.LineId);

    public static FixDto ToFixDto(this BusState bus) => new(
        bus.RecordedAt.ToUnixTimeSeconds(), bus.Point.Lat, bus.Point.Lon, bus.AlongMetres, bus.Trip?.LineId);

    /// <param name="ghostTrip">The missing trip, for a possible ghost.</param>
    public static AlertDto ToDto(this Alert alert, TripPlan? ghostTrip) => new(
        alert.Id, Name(alert.Kind), alert.RouteId, alert.RouteName, alert.Message, alert.Location.Lat, alert.Location.Lon,
        alert.RaisedAt.ToUnixTimeSeconds(), alert.ClosedAt?.ToUnixTimeSeconds(), Name(alert.Outcome), [.. alert.VehicleIds],
        ghostTrip is null ? null : ToGhostPath(ghostTrip));

    public static LineDto ToDto(this RouteLine line, string id) => new(
        id, [.. line.Points.Select(ToCoordinates)], [.. line.CumulativeMetres]);

    public static double[] ToCoordinates(this GeoPoint point) => [point.Lon, point.Lat];

    public static double[] ToBounds(this CityArea area) => [area.MinLon, area.MinLat, area.MaxLon, area.MaxLat];

    private static GhostPathDto ToGhostPath(TripPlan trip) => new(
        trip.LineId, [.. trip.Stops.Select(stop => new[] { stop.Due.ToUnixTimeSeconds(), stop.AlongMetres })]);

    private static string Name<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
