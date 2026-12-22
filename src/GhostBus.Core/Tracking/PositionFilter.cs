using GhostBus.Core.Geo;
using GhostBus.Core.Recording;

namespace GhostBus.Core.Tracking;

public enum FilterResult
{
    Accepted,
    Duplicate,
    OutsideCity,
    TooOld,
    InFuture,
    ImpossibleJump,
}

/// <summary>
/// Decides whether a reported position can be trusted. A rejected position is never used to judge
/// the next one, so a single wild GPS reading does no lasting harm.
/// </summary>
public sealed class PositionFilter(TrackingOptions options)
{
    private readonly Dictionary<string, RawPosition> _lastAccepted = [];

    public FilterResult Check(RawPosition position, DateTimeOffset now)
    {
        var previous = _lastAccepted.GetValueOrDefault(position.VehicleId);
        var result = Judge(position, previous, now);
        if (result == FilterResult.Accepted)
        {
            _lastAccepted[position.VehicleId] = position;
        }

        return result;
    }

    private FilterResult Judge(RawPosition position, RawPosition? previous, DateTimeOffset now) => position switch
    {
        _ when position.RecordedAt <= previous?.RecordedAt => FilterResult.Duplicate,
        _ when !options.Area.Contains(position.Point) => FilterResult.OutsideCity,
        _ when now - position.RecordedAt > options.MaxAge => FilterResult.TooOld,
        _ when position.RecordedAt - now > options.MaxFuture => FilterResult.InFuture,
        _ when previous is not null && SpeedKmh(previous, position) > options.MaxSpeedKmh => FilterResult.ImpossibleJump,
        _ => FilterResult.Accepted,
    };

    private static double SpeedKmh(RawPosition from, RawPosition to) =>
        GeoMath.DistanceMetres(from.Point, to.Point) / 1000 / (to.RecordedAt - from.RecordedAt).TotalHours;
}
