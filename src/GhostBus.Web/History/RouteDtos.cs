namespace GhostBus.Web.History;

/// <param name="Date">The day shown, or null when no day has been summarised yet.</param>
/// <param name="Dates">Every day that can be chosen, newest first.</param>
public sealed record ProblemRoutesDto(DateOnly? Date, DateOnly[] Dates, ProblemRouteDto[] Routes);

/// <param name="OnTimeShare">From 0 to 1, or null when there were too few updates to be fair.</param>
public sealed record ProblemRouteDto(string RouteId, string Route, int Ghosts, double? OnTimeShare);

/// <summary>One route on one day. Times are Unix seconds.</summary>
public sealed record RouteDayDto(
    string RouteId, string Route, DateOnly Date, double? OnTimeShare, int UnclearTrips,
    DelayQuarterDto[] Quarters, GhostTripDto[] Ghosts, BunchDto[] Bunching);

/// <param name="MedianDelaySec">Null when no bus reported in this quarter of an hour.</param>
public sealed record DelayQuarterDto(long At, int? MedianDelaySec);

/// <param name="Due">When the trip should have started.</param>
/// <param name="Result">"possibleGhost" or "noSignOfBus".</param>
public sealed record GhostTripDto(long Due, string Result);

/// <param name="To">Null while the buses are still together.</param>
public sealed record BunchDto(long From, long? To);
