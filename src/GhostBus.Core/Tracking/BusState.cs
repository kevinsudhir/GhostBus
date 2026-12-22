using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;

namespace GhostBus.Core.Tracking;

public enum BusStatus
{
    /// <summary>The live data does not say which trip the bus is running.</summary>
    NotMatched,

    /// <summary>The bus is away from its route, for example on a diversion.</summary>
    OffRoute,
    Early,
    OnTime,
    Late,
    VeryLate,
}

/// <summary>What is known about a bus at its latest position.</summary>
/// <param name="AlongMetres">Progress along the route line. Null when not matched or off route.</param>
/// <param name="Delay">Positive when late, negative when early. Null when not matched or off route.</param>
public sealed record BusState(
    string VehicleId,
    GeoPoint Point,
    double? Bearing,
    DateTimeOffset RecordedAt,
    TripPlan? Trip,
    double? AlongMetres,
    BusStatus Status,
    TimeSpan? Delay);
