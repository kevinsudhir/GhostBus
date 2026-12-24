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

/// <summary>One known position of a bus.</summary>
/// <param name="Along">Metres along the line, or null when the bus was not on a known route.</param>
public sealed record FixDto(long At, double Lat, double Lon, double? Along, string? LineId);

/// <param name="At">When the last update was made.</param>
/// <param name="Now">The city's time at this moment. For a recording, this is the recorded time.</param>
/// <param name="Mode">"live" or "recorded".</param>
/// <param name="Bounds">The area of the city: west, south, east, north.</param>
/// <param name="Recent">Each bus's positions from the last two minutes, oldest first, so a new page can show movement at once.</param>
public sealed record LiveSnapshotDto(
    long Seq, long At, long Now, string Mode, string City, double[] Bounds, BusDto[] Buses, IReadOnlyDictionary<string, FixDto[]> Recent,
    AlertDto[] Alerts, string? Notice);

/// <param name="Metres">The distance along the line at each point.</param>
public sealed record LineDto(string Id, double[][] Points, double[] Metres);

/// <param name="Trail">Where the bus has been, as [longitude, latitude, time].</param>
public sealed record BusDetailDto(BusDto Bus, string? Headsign, NextStopDto[] NextStops, double[][] Trail);

public sealed record NextStopDto(string Name, long Due);

/// <param name="Routes">The routes that leave from here.</param>
/// <param name="Towards">Where most of its buses go, to tell apart stops with the same name.</param>
public sealed record StopDto(string Id, string Name, double Lat, double Lon, IReadOnlyList<string> Routes, string Towards);

/// <param name="Total">How many stops match, which can be more than are listed.</param>
public sealed record StopSearchDto(int Total, StopDto[] Stops);

public sealed record StopBoardDto(StopDto Stop, DepartureDto[] Departures);

/// <param name="Due">The timetabled time.</param>
/// <param name="Expected">Null when there is no bus to judge by.</param>
/// <param name="Status">How the bus is running, or null when there is no bus.</param>
/// <param name="AlertId">The alert about this trip, when it seems to have no bus.</param>
public sealed record DepartureDto(
    string TripId, string Route, string Headsign, long Due, long? Expected, string? BusId, string? Status, string? AlertId);
