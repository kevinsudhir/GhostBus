using System.IO.Compression;
using System.Text;
using GhostBus.Core.Geo;

namespace GhostBus.Core.Timetables;

/// <summary>Writes a smaller copy of a timetable that holds only the city's trips and what they refer to.</summary>
internal static class GtfsTrimmer
{
    public static void Write(string sourceZip, string targetZip, CityArea area, DateOnly from, DateOnly to)
    {
        using var source = ZipFile.OpenRead(sourceZip);
        using var target = ZipFile.Open(targetZip, ZipArchiveMode.Create);

        var trips = GtfsSelection.FindTrips(source, area, from, to);
        var services = trips.Values.Select(trip => trip.ServiceId).ToHashSet();
        var shapes = trips.Values.Select(trip => trip.ShapeId).ToHashSet();
        var routes = trips.Values.Select(trip => trip.RouteId).ToHashSet();
        var agencies = new HashSet<string>();
        var stops = new HashSet<string>();

        // Stop times come before stops, and routes before agencies, because each finds what the next one needs.
        Copy("trips.txt", "trip_id", trips.ContainsKey);
        Copy("stop_times.txt", "trip_id", trips.ContainsKey, collect: ("stop_id", stops));
        Copy("stops.txt", "stop_id", stops.Contains);
        Copy("routes.txt", "route_id", routes.Contains, collect: ("agency_id", agencies));
        Copy("agency.txt", "agency_id", agencies.Contains);
        Copy("calendar.txt", "service_id", services.Contains);
        Copy("calendar_dates.txt", "service_id", services.Contains);
        Copy("shapes.txt", "shape_id", shapes.Contains);

        void Copy(string fileName, string keyColumn, Func<string, bool> isWanted, (string Column, HashSet<string> Values)? collect = null)
        {
            using var table = GtfsTable.OpenIfPresent(source, fileName);
            if (table is null)
            {
                return;
            }

            using var output = new BufferedStream(target.CreateEntry(fileName).Open(), 64 * 1024);
            WriteLine(output, Encoding.UTF8.GetBytes(string.Join(',', table.Header)));

            // A timetable with a single agency may leave its ID out, so rows without a key column are kept.
            var key = table.Optional(keyColumn);
            var collected = collect is { } wanted ? table.Optional(wanted.Column) : -1;
            while (table.Read())
            {
                if (key < 0 || isWanted(table.Text(key)))
                {
                    WriteLine(output, table.RawRow);
                    collect?.Values.Add(table.Text(collected));
                }
            }
        }
    }

    private static void WriteLine(Stream output, ReadOnlySpan<byte> line)
    {
        output.Write(line);
        output.WriteByte((byte)'\n');
    }
}
