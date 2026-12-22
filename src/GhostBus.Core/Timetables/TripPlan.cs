using GhostBus.Core.Geo;

namespace GhostBus.Core.Timetables;

/// <summary>Identifies one run of a trip. The same trip ID is used again on other days.</summary>
public readonly record struct TripKey(string TripId, DateOnly ServiceDate);

/// <summary>A planned stop, with its distance along the route line.</summary>
public sealed record StopCall(string StopId, string Name, GeoPoint Location, DateTimeOffset Due, double AlongMetres);

/// <summary>One planned bus journey on one day. Stops are in travel order.</summary>
public sealed record TripPlan(
    TripKey Key,
    string RouteId,
    string RouteName,
    string OperatorId,
    int Direction,
    string Headsign,
    string LineId,
    RouteLine Line,
    IReadOnlyList<StopCall> Stops,
    bool StartsInCity)
{
    public IReadOnlyList<StopCall> Stops { get; init; } = Stops.Count >= 2
        ? Stops
        : throw new ArgumentException("A trip needs at least two stops.", nameof(Stops));

    public DateTimeOffset Start => Stops[0].Due;

    public DateTimeOffset End => Stops[^1].Due;

    /// <summary>
    /// Describes the journey itself. Timetables sometimes list one journey twice under different
    /// trip IDs, and both copies share this key.
    /// </summary>
    public string JourneyKey =>
        $"{OperatorId}|{RouteName}|{Direction}|{Stops[0].StopId}|{Start.ToUnixTimeSeconds()}";

    /// <summary>When the bus should reach a distance along the line.</summary>
    public DateTimeOffset DueAt(double alongMetres)
    {
        var next = FirstStop(stop => stop.AlongMetres > alongMetres);
        if (next == 0)
        {
            return Start;
        }

        if (next == Stops.Count)
        {
            return End;
        }

        var (from, to) = (Stops[next - 1], Stops[next]);
        var fraction = (alongMetres - from.AlongMetres) / (to.AlongMetres - from.AlongMetres);
        return from.Due + ((to.Due - from.Due) * fraction);
    }

    /// <summary>How far along the line the bus should be at a given time.</summary>
    public double AlongAt(DateTimeOffset time)
    {
        var next = FirstStop(stop => stop.Due > time);
        if (next == 0)
        {
            return Stops[0].AlongMetres;
        }

        if (next == Stops.Count)
        {
            return Stops[^1].AlongMetres;
        }

        var (from, to) = (Stops[next - 1], Stops[next]);
        return double.Lerp(from.AlongMetres, to.AlongMetres, (time - from.Due) / (to.Due - from.Due));
    }

    /// <summary>Index of the first matching stop, or the number of stops when none match.</summary>
    private int FirstStop(Func<StopCall, bool> matches)
    {
        var index = 0;
        while (index < Stops.Count && !matches(Stops[index]))
        {
            index++;
        }

        return index;
    }
}
