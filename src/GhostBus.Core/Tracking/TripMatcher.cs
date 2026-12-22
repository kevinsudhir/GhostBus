using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;

namespace GhostBus.Core.Tracking;

/// <summary>
/// Finds the timetabled trip a bus is running. Trip IDs drop out of the live data now and then,
/// so a bus stays on its trip for a few minutes unless it has finished.
/// </summary>
public sealed class TripMatcher(ITimetable timetable, TrackingOptions options)
{
    private readonly record struct Assignment(TripPlan Trip, DateTimeOffset MatchedAt, double AlongMetres);

    private readonly Dictionary<string, Assignment> _assignments = [];

    public TripPlan? Match(RawPosition position)
    {
        var hasPrevious = _assignments.TryGetValue(position.VehicleId, out var previous);

        TripPlan? trip;
        DateTimeOffset matchedAt;
        if (position.TripId is { } tripId)
        {
            trip = timetable.Find(tripId, position.ServiceDate, position.RecordedAt);
            matchedAt = position.RecordedAt;
        }
        else
        {
            var isKept = hasPrevious && !HasFinished(previous) && position.RecordedAt - previous.MatchedAt <= options.KeepTripFor;
            trip = isKept ? previous.Trip : null;
            matchedAt = previous.MatchedAt;
        }

        if (trip is null)
        {
            _assignments.Remove(position.VehicleId);
            return null;
        }

        double? progress = hasPrevious && previous.Trip.Key == trip.Key ? previous.AlongMetres : null;
        _assignments[position.VehicleId] =
            new Assignment(trip, matchedAt, trip.Line.Nearest(position.Point, progress).AlongMetres);
        return trip;
    }

    private bool HasFinished(Assignment assignment) =>
        assignment.AlongMetres > assignment.Trip.Stops[^1].AlongMetres - options.AtTerminusMetres;
}
