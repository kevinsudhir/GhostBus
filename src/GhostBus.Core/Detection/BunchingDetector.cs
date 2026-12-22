using System.Globalization;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Detection;

/// <summary>
/// Raises an alert when two buses that should be spread out are running together. Buses report at
/// different moments, so a pair is only considered apart after a short while.
/// </summary>
public sealed class BunchingDetector(TrackingOptions options)
{
    private sealed record Pair(DateTimeOffset Since, DateTimeOffset LastTogether, Alert? Alert);

    private readonly Dictionary<(string, string), Pair> _pairs = [];

    /// <summary>Returns only alerts that are new or have changed.</summary>
    public IReadOnlyList<Alert> Update(IReadOnlyCollection<BusState> buses, DateTimeOffset now)
    {
        var changes = new List<Alert>();
        foreach (var (first, second) in PossiblePairs(buses))
        {
            if (FindBusBehind(first, second) is not { } behind)
            {
                continue;
            }

            var key = (first.VehicleId, second.VehicleId);
            var pair = _pairs.TryGetValue(key, out var known) ? known with { LastTogether = now } : new Pair(now, now, null);
            if (pair.Alert is null && now - pair.Since >= options.BunchDuration)
            {
                pair = pair with { Alert = Raise(first, second, behind, pair.Since, now) };
                changes.Add(pair.Alert);
            }

            _pairs[key] = pair;
        }

        foreach (var (key, pair) in _pairs.Where(pair => now - pair.Value.LastTogether >= options.BunchApartFor).ToList())
        {
            _pairs.Remove(key);
            if (pair.Alert is { } alert)
            {
                changes.Add(alert.Close(AlertOutcome.Resolved, now));
            }
        }

        return changes;
    }

    /// <summary>Every two buses on the same route and direction, away from the ends of the route.</summary>
    private IEnumerable<(BusState First, BusState Second)> PossiblePairs(IReadOnlyCollection<BusState> buses)
    {
        var groups = buses.Where(IsAwayFromEnds).GroupBy(bus => (bus.Trip!.RouteId, bus.Trip.Direction));
        foreach (var group in groups)
        {
            var ordered = group.OrderBy(bus => bus.VehicleId, StringComparer.Ordinal).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                for (var j = i + 1; j < ordered.Count; j++)
                {
                    yield return (ordered[i], ordered[j]);
                }
            }
        }
    }

    private bool IsAwayFromEnds(BusState bus) =>
        bus is { Trip: { } trip, AlongMetres: { } along }
        && along >= trip.Stops[0].AlongMetres + options.RouteEndMetres
        && along <= trip.Stops[^1].AlongMetres - options.RouteEndMetres;

    /// <summary>Returns the bus behind when the two are bunched, otherwise null.</summary>
    private BusState? FindBusBehind(BusState first, BusState second)
    {
        if (PlaceOnLineOf(second, first) is not { } firstAlong)
        {
            return null;
        }

        var secondAlong = second.AlongMetres!.Value;
        var plannedGap = first.Trip!.DueAt(first.AlongMetres!.Value) - second.Trip!.DueAt(firstAlong);
        var isBunched = Math.Abs(firstAlong - secondAlong) <= options.BunchDistanceMetres
            && plannedGap.Duration() >= options.BunchMinPlannedGap;

        return isBunched ? (firstAlong <= secondAlong ? first : second) : null;
    }

    /// <summary>
    /// A route can have several versions that share most of their streets. Distances along different
    /// lines cannot be compared, so the bus is placed on the other bus's line first.
    /// </summary>
    private double? PlaceOnLineOf(BusState other, BusState bus)
    {
        if (bus.Trip!.LineId == other.Trip!.LineId)
        {
            return bus.AlongMetres;
        }

        var passes = other.Trip.Line.PassesNear(bus.Point)
            .Where(pass => pass.OffsetMetres <= options.FollowOffsetMetres)
            .ToList();
        return passes.Count == 0 ? null : passes.MinBy(pass => Math.Abs(pass.AlongMetres - other.AlongMetres!.Value)).AlongMetres;
    }

    private static Alert Raise(BusState first, BusState second, BusState behind, DateTimeOffset since, DateTimeOffset now)
    {
        var trip = behind.Trip!;
        var id = string.Create(CultureInfo.InvariantCulture,
            $"bunch:{trip.RouteId}:{trip.Direction}:{first.VehicleId}:{second.VehicleId}:{since.ToUnixTimeSeconds()}");

        return new Alert(id, AlertKind.Bunching, trip.RouteId, trip.RouteName, "2 buses together", behind.Point, now,
            ClosedAt: null, AlertOutcome.Open, Trip: null, [first.VehicleId, second.VehicleId]);
    }
}
