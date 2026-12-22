using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;

namespace GhostBus.Core.Detection;

public enum AlertKind
{
    PossibleGhost,
    Bunching,
    VeryLate,
}

public enum AlertOutcome
{
    Open,
    Resolved,

    /// <summary>A possible ghost whose bus turned up after all.</summary>
    StartedLate,

    /// <summary>A possible ghost that the data can no longer support either way.</summary>
    Unclear,

    /// <summary>A possible ghost whose trip should have finished without a bus being seen.</summary>
    NoSignOfBus,
}

/// <summary>Something worth a visitor's attention.</summary>
/// <param name="Id">Built from facts, so processing the same data again gives the same alert.</param>
public sealed record Alert(
    string Id,
    AlertKind Kind,
    string RouteId,
    string RouteName,
    string Message,
    GeoPoint Location,
    DateTimeOffset RaisedAt,
    DateTimeOffset? ClosedAt,
    AlertOutcome Outcome,
    TripKey? Trip,
    IReadOnlyList<string> VehicleIds)
{
    public Alert Close(AlertOutcome outcome, DateTimeOffset now) => this with { Outcome = outcome, ClosedAt = now };
}
