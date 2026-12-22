using GhostBus.Core.Detection;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Core;

/// <summary>Everything that changed as a result of one snapshot.</summary>
public sealed record CityUpdate(
    DateTimeOffset At,
    IReadOnlyList<BusState> Changed,
    IReadOnlyList<string> Removed,
    IReadOnlyList<Alert> Alerts,
    IReadOnlyList<TripCheck> Checks,
    HealthState Health);

/// <summary>
/// Follows every bus in the city. Time comes only from the snapshots, so the same recording always gives
/// the same result, however fast it is played.
/// </summary>
public sealed class CityTracker
{
    private readonly TrackingOptions _options;
    private readonly CurrentTimetable _timetable;
    private readonly PositionFilter _filter;
    private readonly TripMatcher _matcher;
    private readonly DelayCalculator _delays;
    private readonly LatenessDetector _lateness;
    private readonly BunchingDetector _bunching;
    private readonly FeedHealth _feedHealth;
    private readonly GhostDetector _ghosts;

    private readonly Dictionary<string, BusState> _buses = [];
    private readonly Dictionary<string, Alert> _openAlerts = [];
    private CityUpdate? _last;

    public CityTracker(ITimetable timetable, TrackingOptions options)
    {
        _options = options;
        _timetable = new CurrentTimetable(timetable);
        _filter = new PositionFilter(options);
        _matcher = new TripMatcher(_timetable, options);
        _delays = new DelayCalculator(options);
        _lateness = new LatenessDetector(options);
        _bunching = new BunchingDetector(options);
        _feedHealth = new FeedHealth(_timetable, options);
        _ghosts = new GhostDetector(_timetable, options);
    }

    public IReadOnlyCollection<BusState> Buses => _buses.Values;

    public IReadOnlyCollection<Alert> OpenAlerts => _openAlerts.Values;

    /// <summary>Switches to a newer timetable without disturbing trips that are already running.</summary>
    public void UseTimetable(ITimetable timetable) => _timetable.Replace(timetable);

    public CityUpdate Process(FeedSnapshot snapshot)
    {
        var now = snapshot.TakenAt;
        if (_last is not null && now <= _last.At)
        {
            return new CityUpdate(_last.At, [], [], [], [], _last.Health);
        }

        var changed = UpdateBuses(snapshot);
        var removed = RemoveSilentBuses(now);
        var health = _feedHealth.Update(changed, now);
        var (ghostAlerts, checks) = _ghosts.Update(changed, health, now);

        // A bus that has stopped reporting has probably moved on, so it cannot be judged as bunched.
        var reporting = _buses.Values.Where(bus => now - bus.RecordedAt <= _options.FadeAfter).ToList();
        List<Alert> alerts = [.. _lateness.Update(_buses.Values, now), .. _bunching.Update(reporting, now), .. ghostAlerts];
        foreach (var alert in alerts)
        {
            if (alert.Outcome == AlertOutcome.Open)
            {
                _openAlerts[alert.Id] = alert;
            }
            else
            {
                _openAlerts.Remove(alert.Id);
            }
        }

        return _last = new CityUpdate(now, changed, removed, alerts, checks, health);
    }

    private List<BusState> UpdateBuses(FeedSnapshot snapshot)
    {
        var changed = new List<BusState>();
        foreach (var position in snapshot.Positions)
        {
            if (_filter.Check(position, snapshot.TakenAt) == FilterResult.Accepted)
            {
                var previous = _buses.GetValueOrDefault(position.VehicleId);
                var bus = _delays.Calculate(position, _matcher.Match(position), previous);
                _buses[position.VehicleId] = bus;
                changed.Add(bus);
            }
        }

        return changed;
    }

    private List<string> RemoveSilentBuses(DateTimeOffset now)
    {
        var silent = _buses.Values.Where(bus => now - bus.RecordedAt > _options.RemoveAfter).Select(bus => bus.VehicleId).ToList();
        silent.ForEach(vehicleId => _buses.Remove(vehicleId));
        return silent;
    }

    /// <summary>
    /// Lets the timetable change overnight. Trip IDs can change with it, and buses may go on reporting old
    /// ones for a while, so the previous timetable is still used to look trips up.
    /// </summary>
    private sealed class CurrentTimetable(ITimetable current) : ITimetable
    {
        private ITimetable _current = current;
        private ITimetable? _previous;

        public void Replace(ITimetable timetable) => (_previous, _current) = (_current, timetable);

        public TripPlan? Find(string tripId, DateOnly? serviceDate, DateTimeOffset now) =>
            _current.Find(tripId, serviceDate, now) ?? _previous?.Find(tripId, serviceDate, now);

        public IReadOnlyList<TripPlan> StartingBetween(DateTimeOffset from, DateTimeOffset until) =>
            _current.StartingBetween(from, until);
    }
}
