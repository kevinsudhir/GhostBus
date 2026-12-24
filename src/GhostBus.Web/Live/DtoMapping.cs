using System.Text.Json;
using GhostBus.Core.Detection;
using GhostBus.Core.Geo;
using GhostBus.Core.Stops;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;

namespace GhostBus.Web.Live;

internal static class DtoMapping
{
    public static BusDto ToDto(this BusState bus) => new(
        bus.VehicleId, bus.Point.Lat, bus.Point.Lon, bus.Bearing, bus.RecordedAt.ToUnixTimeSeconds(),
        bus.Trip?.RouteId, bus.Trip?.RouteName, bus.Status.ToName(), (int?)bus.Delay?.TotalSeconds, bus.AlongMetres, bus.Trip?.LineId);

    public static FixDto ToFixDto(this BusState bus) => new(
        bus.RecordedAt.ToUnixTimeSeconds(), bus.Point.Lat, bus.Point.Lon, bus.AlongMetres, bus.Trip?.LineId);

    /// <param name="ghostTrip">The missing trip, for a possible ghost.</param>
    public static AlertDto ToDto(this Alert alert, TripPlan? ghostTrip) => new(
        alert.Id, alert.Kind.ToName(), alert.RouteId, alert.RouteName, alert.Message, alert.Location.Lat, alert.Location.Lon,
        alert.RaisedAt.ToUnixTimeSeconds(), alert.ClosedAt?.ToUnixTimeSeconds(), alert.Outcome.ToName(), [.. alert.VehicleIds],
        ghostTrip is null ? null : ToGhostPath(ghostTrip));

    public static AlertDto ToDto(this AlertEntity alert, GhostPathDto? ghost) => new(
        alert.AlertId, alert.Kind.ToName(), alert.RouteId, alert.RouteName, alert.Message, alert.Location.Y, alert.Location.X,
        alert.RaisedAt.ToUnixTimeSeconds(), alert.ClosedAt?.ToUnixTimeSeconds(), alert.Outcome.ToName(), alert.VehicleIds, ghost);

    public static StopDto ToDto(this BusStop stop) => new(
        stop.Id, stop.Name, stop.Location.Lat, stop.Location.Lon, stop.Routes, stop.Towards);

    public static DepartureDto ToDto(this Departure departure) => new(
        departure.Trip.Key.TripId, departure.Trip.RouteName, departure.Trip.Headsign,
        departure.Due.ToUnixTimeSeconds(), departure.Expected?.ToUnixTimeSeconds(),
        departure.Bus?.VehicleId, departure.Bus?.Status.ToName(), departure.Ghost?.Id);

    /// <summary>The timetable of a missing trip, from its stored stops in order.</summary>
    public static GhostPathDto ToGhostPath(this IEnumerable<TripStopEntity> stops, string lineId, DateOnly date) => new(
        lineId, [.. stops.Select(stop => new[]
        {
            ServiceTime.ToUtc(date, TimeSpan.FromSeconds(stop.DueSeconds)).ToUnixTimeSeconds(), stop.AlongMetres,
        })]);

    public static LineDto ToDto(this RouteLine line, string id) => new(
        id, [.. line.Points.Select(ToCoordinates)], [.. line.CumulativeMetres]);

    public static double[] ToCoordinates(this GeoPoint point) => [point.Lon, point.Lat];

    public static double[] ToBounds(this CityArea area) => [area.MinLon, area.MinLat, area.MaxLon, area.MaxLat];

    private static GhostPathDto ToGhostPath(TripPlan trip) => new(
        trip.LineId, [.. trip.Stops.Select(stop => new[] { stop.Due.ToUnixTimeSeconds(), stop.AlongMetres })]);

    public static string ToName<T>(this T value)
        where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
