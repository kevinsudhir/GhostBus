using System.IO.Compression;
using GhostBus.Core.Geo;

namespace GhostBus.Core.Timetables;

internal sealed record GtfsStop(string Id, string Name, GeoPoint Location);

internal static class GtfsStops
{
    /// <summary>Reads the wanted stops. Stops without a usable position are left out.</summary>
    public static Dictionary<string, GtfsStop> Read(ZipArchive archive, Func<string, GeoPoint, bool> isWanted)
    {
        var found = new Dictionary<string, GtfsStop>();

        using var stops = GtfsTable.Open(archive, "stops.txt");
        var (id, name) = (stops.Required("stop_id"), stops.Optional("stop_name"));
        var (latitude, longitude) = (stops.Required("stop_lat"), stops.Required("stop_lon"));
        while (stops.Read())
        {
            if (stops.Number(latitude) is { } lat && stops.Number(longitude) is { } lon)
            {
                var (stopId, location) = (stops.Text(id), new GeoPoint(lat, lon));
                if (isWanted(stopId, location))
                {
                    found[stopId] = new GtfsStop(stopId, stops.Text(name), location);
                }
            }
        }

        return found;
    }
}
