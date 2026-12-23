namespace GhostBus.Web.History;

/// <param name="From">When the replay opens, in Unix seconds.</param>
public sealed record ReplayRunDto(Guid Id, DateOnly Date, long From, long To);

/// <summary>Part of a bus's day on one route. A bus that changes route has several.</summary>
/// <param name="Points">Each is [time, latitude, longitude, metres along the line, status], to keep long replays small.</param>
public sealed record ReplaySeriesDto(string Id, string? Route, string? LineId, object?[][] Points);
