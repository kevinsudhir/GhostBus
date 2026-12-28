using GhostBus.Core;
using GhostBus.Core.Detection;
using GhostBus.Core.Stops;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.Running;
using Microsoft.AspNetCore.SignalR;

namespace GhostBus.Web.Live;

/// <summary>The city as visitors see it now.</summary>
public sealed class LiveState(IHubContext<CityHub> hub, CityOptions city, TrackingOptions tracking, TimeProvider time, BodsClient? bods = null) : IUpdateSink
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, BusState> _buses = [];
    private readonly Dictionary<string, Alert> _openAlerts = [];
    private readonly RecentPositions _recent = new();
    private ITimetable? _timetable;
    private Lazy<StopDirectory>? _stops;
    private string? _notice = "Getting the city ready. This can take a few minutes the first time.";
    private DateTimeOffset _at;
    private DateTimeOffset _publishedAt;
    private Guid? _runId;
    private long _seq;

    public Task BeginAsync(
        RunEntity run,
        ITimetable timetable,
        IReadOnlyCollection<BusState> buses,
        IReadOnlyCollection<BusState> recent,
        IReadOnlyCollection<Alert> openAlerts,
        CancellationToken ct)
    {
        lock (_lock)
        {
            // This number is never sent, so browsers notice the gap and ask for the new picture.
            _seq++;
            _runId = run.Id;
            _timetable = timetable;
            _stops = new Lazy<StopDirectory>(() => new StopDirectory(timetable, tracking.Area)); // Only made if someone searches.
            _notice = null;
            _buses.Clear();
            _openAlerts.Clear();
            _recent.Clear();
            _recent.Add(recent, recent.Count == 0 ? default : recent.Max(bus => bus.RecordedAt));
            Apply(buses, [], openAlerts);
        }

        return Task.CompletedTask;
    }

    public Task PublishAsync(CityUpdate update, FeedProblem problem, CancellationToken ct)
    {
        LiveUpdateDto message;
        lock (_lock)
        {
            _seq++;
            _at = update.At;
            _publishedAt = time.GetUtcNow();
            _notice = NoticeFor(problem, update.Health);
            Apply(update.Changed, update.Removed, update.Alerts);
            _recent.Add(update.Changed, update.At);
            _recent.Remove(update.Removed);
            message = new LiveUpdateDto(
                _seq, _at.ToUnixTimeSeconds(), [.. update.Changed.Select(bus => bus.ToDto())], [.. update.Removed],
                [.. update.Alerts.Select(ToDto)], _notice);

            GhostBusMetrics.Buses.Record(_buses.Count);
            GhostBusMetrics.OpenAlerts.Record(_openAlerts.Count);
            GhostBusMetrics.MatchedShare.Record(
                _buses.Count == 0 ? 0 : (double)_buses.Values.Count(bus => bus.Trip is not null) / _buses.Count);
        }

        return hub.Clients.All.SendAsync(CityHub.UpdateEvent, message, ct);
    }

    public Task EndRecordingAsync(CancellationToken ct)
    {
        LiveUpdateDto message;
        lock (_lock)
        {
            _seq++;
            _notice = "The recording has ended. It starts again in a moment.";
            message = new LiveUpdateDto(_seq, _at.ToUnixTimeSeconds(), [], [], [], _notice);
        }

        return hub.Clients.All.SendAsync(CityHub.UpdateEvent, message, ct);
    }

    public LiveSnapshotDto Snapshot()
    {
        lock (_lock)
        {
            return new LiveSnapshotDto(
                _seq, _at.ToUnixTimeSeconds(), CityTime().ToUnixTimeSeconds(), bods is null ? "recorded" : "live", city.Name, tracking.Area.ToBounds(),
                [.. _buses.Values.Select(bus => bus.ToDto())], RecentFixes(), [.. _openAlerts.Values.Select(ToDto)], _notice);
        }
    }

    /// <summary>A bus that is on the map now, with the run its history is stored under.</summary>
    public (Guid RunId, BusState Bus)? FindBus(string vehicleId)
    {
        lock (_lock)
        {
            return _runId is { } runId && _buses.TryGetValue(vehicleId, out var bus) ? (runId, bus) : null;
        }
    }

    public StopMatches SearchStops(string text, int limit) => StopsNow()?.Search(text, limit) ?? new StopMatches(0, []);

    /// <summary>A stop and the next buses to leave it, or null when there is no such stop.</summary>
    public (BusStop Stop, IReadOnlyList<Departure> Departures)? FindDepartures(string stopId, int limit)
    {
        ITimetable timetable;
        BusState[] buses;
        Alert[] alerts;
        DateTimeOffset now;
        lock (_lock)
        {
            if (_timetable is null)
            {
                return null;
            }

            (timetable, buses, alerts, now) = (_timetable, [.. _buses.Values], [.. _openAlerts.Values], CityTime());
        }

        return StopsNow()?.Find(stopId) is { } stop
            ? (stop, DepartureBoard.Next(timetable, stopId, buses, alerts, now, limit))
            : null;
    }

    /// <summary>Listing the stops takes a moment the first time, so it must not hold up new positions.</summary>
    private StopDirectory? StopsNow()
    {
        Lazy<StopDirectory>? stops;
        lock (_lock)
        {
            stops = _stops;
        }

        return stops?.Value;
    }

    private static string? NoticeFor(FeedProblem problem, HealthState health) => problem switch
    {
        FeedProblem.KeyRejected => "The bus data key was not accepted. Check BODS_API_KEY.",
        _ when health.FeedPaused => "Live data has stopped arriving. Ghost bus checks are paused.",
        _ when health.PausedOperators.Count > 0 => "Ghost bus checks are paused for some operators because of data gaps.",
        _ => null,
    };

    /// <summary>The time now in the city, which for a recording is the recorded time.</summary>
    private DateTimeOffset CityTime() => _publishedAt == default ? _at : _at + (time.GetUtcNow() - _publishedAt);

    private Dictionary<string, FixDto[]> RecentFixes() => _recent.All
        .GroupBy(bus => bus.VehicleId)
        .ToDictionary(fixes => fixes.Key, fixes => fixes.Select(bus => bus.ToFixDto()).ToArray());

    private void Apply(IEnumerable<BusState> changed, IEnumerable<string> removed, IEnumerable<Alert> alerts)
    {
        foreach (var bus in changed)
        {
            _buses[bus.VehicleId] = bus;
        }

        foreach (var vehicleId in removed)
        {
            _buses.Remove(vehicleId);
        }

        foreach (var alert in alerts)
        {
            if (alert.ClosedAt is null)
            {
                _openAlerts[alert.Id] = alert;
            }
            else
            {
                _openAlerts.Remove(alert.Id);
            }
        }
    }

    private AlertDto ToDto(Alert alert)
    {
        var ghostTrip = alert is { Kind: AlertKind.PossibleGhost, Trip: { } trip }
            ? _timetable?.Find(trip.TripId, trip.ServiceDate, alert.RaisedAt)
            : null;
        return alert.ToDto(ghostTrip);
    }
}
