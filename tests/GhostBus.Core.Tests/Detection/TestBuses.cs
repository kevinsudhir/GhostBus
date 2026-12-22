using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Tests.Detection;

internal static class TestBuses
{
    /// <summary>A bus on a trip, with the lateness it would have at the given time.</summary>
    public static BusState OnTrip(string vehicleId, TripPlan trip, double along, DateTimeOffset at)
    {
        var delay = at - trip.DueAt(along);
        return new BusState(vehicleId, trip.Line.PointAt(along), 0, at, trip, along,
            new DelayCalculator(new TrackingOptions()).StatusFor(delay), delay);
    }

    public static BusState NotMatched(BusState bus) =>
        bus with { Trip = null, AlongMetres = null, Status = BusStatus.NotMatched, Delay = null };

    public static BusState OffRoute(BusState bus) =>
        bus with { AlongMetres = null, Status = BusStatus.OffRoute, Delay = null };
}
