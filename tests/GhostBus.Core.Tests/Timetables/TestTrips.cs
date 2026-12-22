using System.Globalization;
using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;

namespace GhostBus.Core.Tests.Timetables;

/// <summary>Builds small trips on a straight line that runs north from Leeds city centre.</summary>
internal static class TestTrips
{
    private static readonly RouteLine Line = new([new GeoPoint(53.80, -1.55), new GeoPoint(53.90, -1.55)]);

    public static DateTimeOffset Utc(string time) =>
        DateTimeOffset.Parse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    public static TripPlan Trip(string tripId, string serviceDate, params (string Time, double AlongMetres)[] stops)
    {
        var date = DateOnly.Parse(serviceDate, CultureInfo.InvariantCulture);
        var calls = stops.Select((stop, index) =>
        {
            Assert.True(ServiceTime.TryParse(stop.Time, out var time));
            return new StopCall($"stop{index + 1}", $"Stop {index + 1}", Line.PointAt(stop.AlongMetres),
                ServiceTime.ToUtc(date, time), stop.AlongMetres);
        }).ToList();

        return new TripPlan(new TripKey(tripId, date), RouteId: "r49", RouteName: "49", OperatorId: "op1", Direction: 0,
            Headsign: "City Centre", LineId: "line1", Line, calls, StartsInCity: true);
    }
}
