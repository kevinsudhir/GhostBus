using NetTopologySuite.Geometries;

namespace GhostBus.Web.Data;

/// <summary>One imported timetable. Everything else about the timetable belongs to a version.</summary>
public sealed class TimetableVersionEntity
{
    public int Id { get; set; }

    public required DateTimeOffset ImportedAt { get; set; }

    public required DateOnly FromDate { get; set; }

    public required DateOnly ToDate { get; set; }

    /// <summary>Only one version is active. A version being imported is not active until it is complete.</summary>
    public bool IsActive { get; set; }
}

public sealed class RouteEntity
{
    public required int VersionId { get; set; }

    public required string RouteId { get; set; }

    public required string Name { get; set; }

    public required string OperatorId { get; set; }
}

public sealed class RouteLineEntity
{
    public required int VersionId { get; set; }

    public required string LineId { get; set; }

    public required LineString Path { get; set; }
}

public sealed class StopEntity
{
    public required int VersionId { get; set; }

    public required string StopId { get; set; }

    public required string Name { get; set; }

    public required Point Location { get; set; }
}

public sealed class TripEntity
{
    public required int VersionId { get; set; }

    public required string TripId { get; set; }

    public required string RouteId { get; set; }

    public required string LineId { get; set; }

    public required int Direction { get; set; }

    public required string Headsign { get; set; }

    public required bool StartsInCity { get; set; }

    /// <summary>The service days on which the trip runs.</summary>
    public required DateOnly[] Dates { get; set; }
}

public sealed class TripStopEntity
{
    public required int VersionId { get; set; }

    public required string TripId { get; set; }

    public required int Position { get; set; }

    public required string StopId { get; set; }

    /// <summary>Seconds since the service day began, which can be more than a day.</summary>
    public required int DueSeconds { get; set; }

    public required double AlongMetres { get; set; }
}
