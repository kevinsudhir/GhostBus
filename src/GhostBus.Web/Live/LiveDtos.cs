namespace GhostBus.Web.Live;

// Times are Unix seconds, and points are [longitude, latitude], which is what map libraries expect.

/// <param name="Along">Metres along the line, or null when the bus is not on a known route.</param>
public sealed record BusDto(
    string Id, double Lat, double Lon, double? Bearing, long At, string? RouteId, string? Route,
    string Status, int? DelaySec, double? Along, string? LineId);

/// <param name="Ghost">Where the missing bus should be. Only for possible ghosts.</param>
public sealed record AlertDto(
    string Id, string Kind, string RouteId, string Route, string Message, double Lat, double Lon,
    long RaisedAt, long? ClosedAt, string Outcome, string[] BusIds, GhostPathDto? Ghost);

/// <param name="Schedule">For each stop, the time it is due and its distance along the line in metres.</param>
public sealed record GhostPathDto(string LineId, double[][] Schedule);

/// <param name="Seq">One more than the last update. A gap means something was missed and a new snapshot is needed.</param>
/// <param name="Buses">Only buses that have changed.</param>
/// <param name="Alerts">Only alerts that have changed, including ones that have just closed.</param>
public sealed record LiveUpdateDto(long Seq, long At, BusDto[] Buses, string[] Removed, AlertDto[] Alerts, string? Notice);

/// <param name="Mode">"live" or "recorded".</param>
public sealed record LiveSnapshotDto(long Seq, long At, string Mode, string City, BusDto[] Buses, AlertDto[] Alerts, string? Notice);

/// <param name="Metres">The distance along the line at each point.</param>
public sealed record LineDto(string Id, double[][] Points, double[] Metres);

public sealed record BusDetailDto(BusDto Bus, string? Headsign, NextStopDto[] NextStops, double[][] Trail);

public sealed record NextStopDto(string Name, long Due);
