using System.Text;
using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;

namespace GhostBus.Core.Stops;

/// <summary>A place where people can get on a bus.</summary>
/// <param name="Routes">The routes that leave from here, in the order people expect: 2 before 10.</param>
/// <param name="Towards">Where most of its buses go. Both sides of a street often have the same stop name.</param>
public sealed record BusStop(string Id, string Name, GeoPoint Location, IReadOnlyList<string> Routes, string Towards);

/// <param name="Total">How many stops match, which can be more than are listed.</param>
public sealed record StopMatches(int Total, IReadOnlyList<BusStop> Stops);

/// <summary>Finds the city's bus stops by name.</summary>
public sealed class StopDirectory
{
    private readonly Dictionary<string, BusStop> _stops;
    private readonly List<(BusStop Stop, string[] Words)> _searchable;

    public StopDirectory(ITimetable timetable, CityArea area)
    {
        // Nobody can get on where a trip ends, so its last stop does not count.
        _stops = timetable.StartingBetween(DateTimeOffset.MinValue, DateTimeOffset.MaxValue)
            .SelectMany(trip => trip.Stops.SkipLast(1).Select(call => (Call: call, trip.RouteName, trip.Headsign)))
            .Where(departure => area.Contains(departure.Call.Location))
            .GroupBy(departure => departure.Call.StopId)
            .ToDictionary(departures => departures.Key, departures =>
            {
                var call = departures.First().Call;
                return new BusStop(call.StopId, call.Name, call.Location,
                    [.. departures.Select(d => d.RouteName).Distinct().OrderBy(NumberOf).ThenBy(route => route, StringComparer.Ordinal)],
                    departures.CountBy(d => d.Headsign).OrderByDescending(h => h.Value).ThenBy(h => h.Key, StringComparer.Ordinal).First().Key);
            });
        _searchable = [.. _stops.Values.Select(stop => (stop, WordsIn(stop.Name)))];
    }

    public BusStop? Find(string stopId) => _stops.GetValueOrDefault(stopId);

    /// <summary>Finds stops where every word searched for begins a word of the name. The busiest come first.</summary>
    public StopMatches Search(string text, int limit)
    {
        var wanted = WordsIn(text);
        if (wanted.Length == 0)
        {
            return new StopMatches(0, []);
        }

        var found = _searchable
            .Where(entry => wanted.All(word => entry.Words.Any(w => w.StartsWith(word, StringComparison.Ordinal))))
            .OrderByDescending(entry => entry.Words[0].StartsWith(wanted[0], StringComparison.Ordinal))
            .ThenByDescending(entry => entry.Stop.Routes.Count)
            .ThenBy(entry => entry.Stop.Name, StringComparer.Ordinal)
            .ThenBy(entry => entry.Stop.Id, StringComparer.Ordinal)
            .Select(entry => entry.Stop)
            .ToList();
        return new StopMatches(found.Count, [.. found.Take(limit)]);
    }

    /// <summary>"St James's Hospital" and "st jamess hospital" give the same words.</summary>
    private static string[] WordsIn(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (char.IsLetterOrDigit(character))
            {
                plain.Append(char.ToLowerInvariant(character));
            }
            else if (character is not ('\'' or '\u2019'))
            {
                plain.Append(' ');
            }
        }

        return plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>The number a route starts with. Routes such as X6 come after the plain numbers.</summary>
    private static int NumberOf(string route)
    {
        var digits = route.AsSpan(0, route.AsSpan().IndexOfAnyExceptInRange('0', '9') is var end and >= 0 ? end : route.Length);
        return int.TryParse(digits, out var number) ? number : int.MaxValue;
    }
}
