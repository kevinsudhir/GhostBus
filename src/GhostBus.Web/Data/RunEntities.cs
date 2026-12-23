using GhostBus.Core.Detection;
using GhostBus.Core.Tracking;
using NetTopologySuite.Geometries;

namespace GhostBus.Web.Data;

public enum RunKind
{
    /// <summary>One day of live data.</summary>
    Live,

    /// <summary>A recording processed at full speed, for visitors to replay.</summary>
    Replay,

    /// <summary>A recording played at normal speed, standing in for live data.</summary>
    DemoLoop,
}

/// <summary>One pass through some bus data. Keeps recorded and live results apart.</summary>
public sealed class RunEntity
{
    public required Guid Id { get; set; }

    public required RunKind Kind { get; set; }

    public required DateOnly ServiceDate { get; set; }

    public required DateTimeOffset StartedAt { get; set; }

    /// <summary>Earlier data only prepares the tracker and is not shown.</summary>
    public required DateTimeOffset VisibleFrom { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>What a replay was made from and with. If this has changed, it is made again.</summary>
    public string? Fingerprint { get; set; }

    /// <summary>Null once the run's detailed positions have been deleted, so its timetable can go too.</summary>
    public int? TimetableVersionId { get; set; }
}

/// <summary>One request for data. Records gaps, which matter as much as positions when a run is rebuilt.</summary>
public sealed class FeedSnapshotEntity
{
    public required Guid RunId { get; set; }

    public required DateTimeOffset TakenAt { get; set; }

    public required bool Succeeded { get; set; }
}

public sealed class BusPositionEntity
{
    public required Guid RunId { get; set; }

    public required string VehicleId { get; set; }

    public required DateTimeOffset RecordedAt { get; set; }

    /// <summary>When the snapshot that contained this position was taken.</summary>
    public required DateTimeOffset SnapshotAt { get; set; }

    public required Point Location { get; set; }

    public double? Bearing { get; set; }

    /// <summary>The trip ID as it was reported, even if it is not in the timetable.</summary>
    public string? ReportedTripId { get; set; }

    public DateOnly? ReportedServiceDate { get; set; }

    public string? RouteId { get; set; }

    public string? LineId { get; set; }

    public double? AlongMetres { get; set; }

    public required BusStatus Status { get; set; }

    public int? DelaySeconds { get; set; }
}

public sealed class TripStatusEntity
{
    public required Guid RunId { get; set; }

    public required string TripId { get; set; }

    public required DateOnly ServiceDate { get; set; }

    public required string RouteId { get; set; }

    /// <summary>When the trip was due to start.</summary>
    public required DateTimeOffset StartsAt { get; set; }

    public required TripCheckResult Result { get; set; }

    public required DateTimeOffset At { get; set; }
}

public sealed class AlertEntity
{
    public required Guid RunId { get; set; }

    public required string AlertId { get; set; }

    public required AlertKind Kind { get; set; }

    public required AlertOutcome Outcome { get; set; }

    public required string RouteId { get; set; }

    public required string RouteName { get; set; }

    public required string Message { get; set; }

    public required Point Location { get; set; }

    public required DateTimeOffset RaisedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public string? TripId { get; set; }

    public DateOnly? ServiceDate { get; set; }

    public required string[] VehicleIds { get; set; }
}

/// <summary>
/// How one route did during a run. Kept for good, unlike the detailed positions it is worked out from.
/// </summary>
public sealed class DailyRouteSummaryEntity
{
    public required Guid RunId { get; set; }

    public required string RouteId { get; set; }

    public required string RouteName { get; set; }

    /// <summary>Updates from buses that were matched and on their route.</summary>
    public required int Updates { get; set; }

    public required int OnTimeUpdates { get; set; }

    /// <summary>Trips with no sign of a bus. Unclear ones are counted separately and never as ghosts.</summary>
    public required int Ghosts { get; set; }

    public required int UnclearTrips { get; set; }

    /// <summary>The start of the first quarter of an hour in <see cref="MedianDelays"/>.</summary>
    public DateTimeOffset? FirstQuarter { get; set; }

    /// <summary>The middle delay in seconds for each quarter of an hour, or null when there were no updates.</summary>
    public required int?[] MedianDelays { get; set; }
}
