using GhostBus.Core.Detection;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Stops;

/// <summary>A bus that is due to leave a stop.</summary>
/// <param name="Expected">Null when there is no bus to judge by, so only the timetable is known.</param>
/// <param name="Ghost">Set when the trip seems to have no bus.</param>
public sealed record Departure(TripPlan Trip, DateTimeOffset Due, DateTimeOffset? Expected, BusState? Bus, Alert? Ghost);

/// <summary>Works out which buses leave a stop next, from the timetable and the buses that can be seen.</summary>
public static class DepartureBoard
{
    private static readonly TimeSpan LongestTrip = TimeSpan.FromHours(4);
    private static readonly TimeSpan LooksAhead = TimeSpan.FromHours(1);

    public static IReadOnlyList<Departure> Next(
        ITimetable timetable, string stopId, IEnumerable<BusState> buses, IEnumerable<Alert> alerts, DateTimeOffset now, int limit)
    {
        // Journeys that are listed twice share a key, and the bus may be reporting either copy.
        var busFor = buses.Where(bus => bus.Trip is not null).ToLookup(bus => bus.Trip!.JourneyKey);
        var ghostFor = alerts
            .Where(alert => alert is { Kind: AlertKind.PossibleGhost, ClosedAt: null, Trip: not null })
            .ToLookup(alert => alert.Trip!.Value);

        return [.. timetable.StartingBetween(now - LongestTrip, now + LooksAhead)
            .Where(trip => trip.Stops.Any(call => call.StopId == stopId))
            .GroupBy(trip => trip.JourneyKey)
            .SelectMany(copies => DeparturesOf(
                copies.First(), stopId, busFor[copies.Key].FirstOrDefault(),
                copies.SelectMany(trip => ghostFor[trip.Key]).FirstOrDefault(), now))
            .Where(departure => (departure.Expected ?? departure.Due) <= now + LooksAhead)
            .OrderBy(departure => departure.Expected ?? departure.Due)
            .ThenBy(departure => departure.Trip.RouteName, StringComparer.Ordinal)
            .Take(limit)];
    }

    /// <summary>A loop can call at the same stop more than once.</summary>
    private static IEnumerable<Departure> DeparturesOf(TripPlan trip, string stopId, BusState? bus, Alert? ghost, DateTimeOffset now)
    {
        foreach (var call in trip.Stops.SkipLast(1).Where(call => call.StopId == stopId))
        {
            if (bus is { AlongMetres: { } along, Delay: { } delay })
            {
                if (along <= call.AlongMetres)
                {
                    // A bus that has not arrived cannot be expected in the past, and none should leave its first stop early.
                    var expected = call.Due + (call == trip.Stops[0] && delay < TimeSpan.Zero ? TimeSpan.Zero : delay);
                    yield return new Departure(trip, call.Due, expected > now ? expected : now, bus, null);
                }
            }
            else if (call.Due >= now)
            {
                yield return new Departure(trip, call.Due, null, bus, bus is null ? ghost : null);
            }
        }
    }
}
