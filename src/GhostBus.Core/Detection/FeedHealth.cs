using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Detection;

public sealed record HealthState(bool FeedPaused, IReadOnlySet<string> PausedOperators);

/// <summary>
/// Decides when the live data is too poor to accuse anyone of a missing bus. If most of an operator's
/// trips have no bus, the likely cause is its data and not its buses.
/// </summary>
public sealed class FeedHealth(ITimetable timetable, TrackingOptions options)
{
    private readonly SeenJourneys _seen = new(options);
    private readonly Dictionary<string, DateOnly> _lastMatchedDay = [];
    private DateTimeOffset? _lastData;

    /// <param name="accepted">Only the buses with a new position since the last update.</param>
    public HealthState Update(IReadOnlyCollection<BusState> accepted, DateTimeOffset now)
    {
        if (accepted.Count > 0 || _lastData is null)
        {
            _lastData = now;
        }

        _seen.Add(accepted, now);
        foreach (var trip in accepted.Select(bus => bus.Trip).OfType<TripPlan>())
        {
            _lastMatchedDay[trip.OperatorId] = trip.Key.ServiceDate;
        }

        return new HealthState(now - _lastData >= options.FeedPauseAfter, FindPausedOperators(now));
    }

    private HashSet<string> FindPausedOperators(DateTimeOffset now) =>
        timetable.StartingBetween(now - options.OperatorWindow, (now - options.GhostWait).AddTicks(1))
            .Where(trip => trip.StartsInCity)
            .DistinctBy(trip => trip.JourneyKey)
            .GroupBy(trip => trip.OperatorId)
            .Where(trips => IsPaused(trips.Key, [.. trips]))
            .Select(trips => trips.Key)
            .ToHashSet();

    private bool IsPaused(string operatorId, List<TripPlan> due) => due.Count >= options.OperatorMinTrips
        ? due.Count(_seen.Contains) < due.Count * options.OperatorMinShare
        : !_lastMatchedDay.TryGetValue(operatorId, out var day) || day < due[^1].Key.ServiceDate;
}
