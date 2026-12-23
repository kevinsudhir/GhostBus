using System.Globalization;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Detection;

public enum TripCheckResult
{
    Seen,
    Unclear,
    PossibleGhost,
    StartedLate,
    NoSignOfBus,
}

/// <summary>The outcome of looking for a trip's bus. A trip has a second one if its possible ghost is resolved.</summary>
public sealed record TripCheck(TripKey Trip, string RouteId, DateTimeOffset Start, TripCheckResult Result, DateTimeOffset At);

/// <summary>
/// Looks for timetabled trips that seem to have no bus. The data has gaps, so a trip is only called a
/// possible ghost when nothing else explains why its bus cannot be seen.
/// </summary>
public sealed class GhostDetector(ITimetable timetable, TrackingOptions options)
{
    private readonly SeenJourneys _seen = new(options);
    private readonly UnmatchedBuses _unmatched = new(options);
    private readonly Dictionary<string, (TripPlan Trip, Alert Alert)> _open = [];
    private DateTimeOffset? _firstData;
    private DateTimeOffset? _lastData;
    private DateTimeOffset? _lastOutage;
    private DateTimeOffset? _checkedUntil;

    /// <param name="accepted">Only the buses with a new position since the last update.</param>
    /// <returns>Only alerts and checks that are new or have changed.</returns>
    public (IReadOnlyList<Alert> Alerts, IReadOnlyList<TripCheck> Checks) Update(
        IReadOnlyCollection<BusState> accepted, HealthState health, DateTimeOffset now)
    {
        RecordData(accepted, now);

        var alerts = new List<Alert>();
        var checks = new List<TripCheck>();
        foreach (var (trip, alert) in _open.Values.ToList())
        {
            if (ResultForOpen(trip, health, now) is var (result, outcome))
            {
                _open.Remove(alert.Id);
                alerts.Add(alert.Close(outcome, now));
                checks.Add(new TripCheck(trip.Key, trip.RouteId, trip.Start, result, now));
            }
        }

        foreach (var trip in TripsToCheck(now))
        {
            var result = ResultForNew(trip, health);
            checks.Add(new TripCheck(trip.Key, trip.RouteId, trip.Start, result, now));
            if (result == TripCheckResult.PossibleGhost)
            {
                var alert = Raise(trip, now);
                _open[alert.Id] = (trip, alert);
                alerts.Add(alert);
            }
        }

        return (alerts, checks);
    }

    private void RecordData(IReadOnlyCollection<BusState> accepted, DateTimeOffset now)
    {
        if (accepted.Count == 0)
        {
            return;
        }

        if (now - _lastData >= options.FeedPauseAfter)
        {
            _lastOutage = now;
        }

        _firstData ??= now;
        _lastData = now;
        _seen.Add(accepted, now);
        _unmatched.Add(accepted, now);
    }

    /// <summary>Trips that have just had long enough to appear, one for each journey.</summary>
    private List<TripPlan> TripsToCheck(DateTimeOffset now)
    {
        var until = (now - options.GhostWait).AddTicks(1);
        var from = _checkedUntil ?? until;
        _checkedUntil = until;

        return [.. timetable.StartingBetween(from, until)
            .Where(trip => trip.StartsInCity && _firstData <= trip.Start - options.GhostLookBack)
            .GroupBy(trip => trip.JourneyKey)
            .Select(copies => copies.MinBy(trip => trip.Key.TripId, StringComparer.Ordinal)!)];
    }

    private TripCheckResult ResultForNew(TripPlan trip, HealthState health)
    {
        if (_seen.Contains(trip))
        {
            return TripCheckResult.Seen;
        }

        var dataIsUnreliable = health.FeedPaused || health.PausedOperators.Contains(trip.OperatorId) || _lastOutage >= trip.Start;
        return dataIsUnreliable || _unmatched.AnyFollowed(trip) ? TripCheckResult.Unclear : TripCheckResult.PossibleGhost;
    }

    /// <summary>What has become of a possible ghost, or null when there is nothing new.</summary>
    private (TripCheckResult Result, AlertOutcome Outcome)? ResultForOpen(TripPlan trip, HealthState health, DateTimeOffset now)
    {
        if (_seen.Contains(trip))
        {
            return (TripCheckResult.StartedLate, AlertOutcome.StartedLate);
        }

        var hasEnded = now >= trip.End;
        if (health.PausedOperators.Contains(trip.OperatorId) || (hasEnded && health.FeedPaused) || _unmatched.AnyFollowed(trip))
        {
            return (TripCheckResult.Unclear, AlertOutcome.Unclear);
        }

        return hasEnded ? (TripCheckResult.NoSignOfBus, AlertOutcome.NoSignOfBus) : null;
    }

    private static Alert Raise(TripPlan trip, DateTimeOffset now)
    {
        var id = string.Create(CultureInfo.InvariantCulture, $"ghost:{trip.Key.ServiceDate:yyyy-MM-dd}:{trip.Key.TripId}");
        var expectedAt = trip.Line.PointAt(trip.AlongAt(now));

        return new Alert(id, AlertKind.PossibleGhost, trip.RouteId, trip.RouteName, "No sign of this bus", expectedAt, now,
            ClosedAt: null, AlertOutcome.Open, trip.Key, []);
    }
}
