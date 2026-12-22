using GhostBus.Core.Geo;

namespace GhostBus.Core.Recording;

/// <summary>One bus position as it was reported, before any checks.</summary>
public sealed record RawPosition(
    string VehicleId,
    GeoPoint Point,
    double? Bearing,
    DateTimeOffset RecordedAt,
    string? TripId,
    DateOnly? ServiceDate);

/// <summary>Everything the feed returned at one moment. A failed request has no positions.</summary>
public sealed record FeedSnapshot(DateTimeOffset TakenAt, bool Succeeded, IReadOnlyList<RawPosition> Positions);
