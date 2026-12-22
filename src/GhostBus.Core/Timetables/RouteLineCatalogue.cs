using System.Buffers.Binary;
using System.Security.Cryptography;
using GhostBus.Core.Geo;

namespace GhostBus.Core.Timetables;

/// <summary>Keeps one copy of each distinct route line, because thousands of trips follow the same path.</summary>
internal sealed class RouteLineCatalogue
{
    private readonly Dictionary<string, RouteLine> _lines = [];

    public (string Id, RouteLine Line) GetOrAdd(IReadOnlyList<GeoPoint> points)
    {
        var id = IdFor(points);
        if (!_lines.TryGetValue(id, out var line))
        {
            _lines[id] = line = new RouteLine(points);
        }

        return (id, line);
    }

    /// <summary>Built from the points themselves, so the same path always has the same ID.</summary>
    private static string IdFor(IReadOnlyList<GeoPoint> points)
    {
        const double UnitsPerDegree = 1_000_000; // About 10 cm.
        var bytes = new byte[points.Count * 8];
        for (var i = 0; i < points.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 8), (int)Math.Round(points[i].Lat * UnitsPerDegree));
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((i * 8) + 4), (int)Math.Round(points[i].Lon * UnitsPerDegree));
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes).AsSpan(0, 8));
    }
}
