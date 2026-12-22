using GhostBus.Core.Timetables;

namespace GhostBus.Core.Recording;

/// <summary>What should happen to one trip in a generated recording. Trips without a script run to time.</summary>
public sealed record TripScript(string TripId, bool NeverRuns = false, TimeSpan Delay = default, bool HideTripId = false);

/// <summary>
/// Generates bus positions from a timetable, so situations such as a missing bus can be created on demand
/// and the expected result is known.
/// </summary>
public static class SyntheticRecording
{
    private static readonly TimeSpan AppearsBefore = TimeSpan.FromMinutes(2);

    public static IEnumerable<FeedSnapshot> Create(
        IReadOnlyList<TripPlan> trips,
        IReadOnlyList<TripScript> scripts,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeSpan interval)
    {
        var scriptByTrip = scripts.ToDictionary(script => script.TripId);
        var running = trips
            .Select(trip => (Trip: trip, Script: scriptByTrip.GetValueOrDefault(trip.Key.TripId) ?? new TripScript(trip.Key.TripId)))
            .Where(bus => !bus.Script.NeverRuns)
            .ToList();

        for (var time = from; time <= to; time += interval)
        {
            yield return new FeedSnapshot(time, Succeeded: true,
                [.. running.Where(bus => IsReporting(bus.Trip, bus.Script, time)).Select(bus => PositionOf(bus.Trip, bus.Script, time))]);
        }
    }

    private static bool IsReporting(TripPlan trip, TripScript script, DateTimeOffset time) =>
        time >= trip.Start + script.Delay - AppearsBefore && time <= trip.End + script.Delay;

    private static RawPosition PositionOf(TripPlan trip, TripScript script, DateTimeOffset time) => new(
        $"bus-{trip.Key.TripId}",
        trip.Line.PointAt(trip.AlongAt(time - script.Delay)),
        Bearing: null,
        time,
        script.HideTripId ? null : trip.Key.TripId,
        script.HideTripId ? null : trip.Key.ServiceDate);
}
