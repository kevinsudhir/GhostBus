using GhostBus.Core.Geo;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;

namespace GhostBus.Core.Tracking;

/// <summary>Works out how far along its route a bus is, and whether it is running to time.</summary>
public sealed class DelayCalculator(TrackingOptions options)
{
    /// <param name="previous">The bus's last known state, which shows how far it had got.</param>
    public BusState Calculate(RawPosition position, TripPlan? trip, BusState? previous)
    {
        if (trip is null)
        {
            return State(BusStatus.NotMatched);
        }

        // Checked by distance to the stop, because a circular route also ends near where it starts.
        var firstStop = trip.Stops[0];
        if (position.RecordedAt < trip.Start
            && GeoMath.DistanceMetres(position.Point, firstStop.Location) <= options.AtTerminusMetres)
        {
            return State(BusStatus.OnTime, firstStop.AlongMetres, TimeSpan.Zero);
        }

        var last = previous?.Trip?.Key == trip.Key ? previous : null;
        var match = Locate(position, trip, last);
        if (match.OffsetMetres > options.OffRouteMetres)
        {
            return State(BusStatus.OffRoute);
        }

        var delay = DelayAt(match.AlongMetres, position.RecordedAt, trip, last);
        if (delay > options.MaxDelay || delay < -options.MaxEarly)
        {
            // Its tracker is probably still set to another trip, so nothing fair can be said about this one.
            trip = null;
            return State(BusStatus.NotMatched);
        }

        return State(StatusFor(delay), match.AlongMetres, delay);

        BusState State(BusStatus status, double? along = null, TimeSpan? delay = null) => new(
            position.VehicleId, position.Point, position.Bearing, position.RecordedAt, trip, along, status, delay);
    }

    public BusStatus StatusFor(TimeSpan delay) => delay switch
    {
        _ when delay < -options.EarlyAfter => BusStatus.Early,
        _ when delay <= options.LateAfter => BusStatus.OnTime,
        _ when delay <= options.VeryLateAfter => BusStatus.Late,
        _ => BusStatus.VeryLate,
    };

    private LineMatch Locate(RawPosition position, TripPlan trip, BusState? last)
    {
        if (last?.AlongMetres is { } previousAlong)
        {
            var maxAdvance = options.MaxAdvanceMetres(position.RecordedAt - last.RecordedAt);
            if (trip.Line.Continue(position.Point, previousAlong, maxAdvance, options.OffRouteMetres) is { } match)
            {
                return match;
            }
        }

        // Without usable history, a street used twice is ambiguous, so choose the pass closest to the timetable.
        var planned = trip.AlongAt(position.RecordedAt);
        return trip.Line.PassesNear(position.Point).MinBy(pass => Math.Abs(pass.AlongMetres - planned));
    }

    private TimeSpan DelayAt(double along, DateTimeOffset time, TripPlan trip, BusState? last)
    {
        // Buses often rest at the last stop. Their delay is the one they arrived with.
        var lastStop = trip.Stops[^1].AlongMetres - options.AtTerminusMetres;
        if (along >= lastStop && last is { AlongMetres: { } lastAlong, Delay: { } arrivalDelay } && lastAlong >= lastStop)
        {
            return arrivalDelay;
        }

        return time - trip.DueAt(along);
    }
}
