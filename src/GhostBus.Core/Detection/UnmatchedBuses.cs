using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Detection;

/// <summary>
/// Remembers where buses without a known trip have been. One of them may be the bus that seems to be missing.
/// </summary>
internal sealed class UnmatchedBuses(TrackingOptions options)
{
    private static readonly TimeSpan RememberFor = TimeSpan.FromMinutes(60);

    private readonly record struct Fix(DateTimeOffset At, GeoPoint Point);

    /// <summary>A guess that the bus joined the route at one place and has been following it since.</summary>
    private readonly record struct Following(double JoinedAt, double Along, int Positions);

    private readonly Dictionary<string, List<Fix>> _trails = [];

    public void Add(IEnumerable<BusState> buses, DateTimeOffset now)
    {
        foreach (var bus in buses)
        {
            if (bus.Trip is not null)
            {
                _trails.Remove(bus.VehicleId);
                continue;
            }

            if (!_trails.TryGetValue(bus.VehicleId, out var trail))
            {
                _trails[bus.VehicleId] = trail = [];
            }

            trail.Add(new Fix(bus.RecordedAt, bus.Point));
        }

        foreach (var (vehicle, trail) in _trails.ToList())
        {
            trail.RemoveAll(fix => fix.At < now - RememberFor);
            if (trail.Count == 0)
            {
                _trails.Remove(vehicle);
            }
        }
    }

    /// <summary>Whether any unmatched bus has travelled along the trip's route, in the right direction.</summary>
    public bool AnyFollowed(TripPlan trip)
    {
        var from = trip.Start - options.GhostLookBack;
        return _trails.Values.Any(trail => HasFollowed(trip.Line, [.. trail.Where(fix => fix.At >= from)]));
    }

    private bool HasFollowed(RouteLine line, List<Fix> trail)
    {
        // A street can be used twice, so every place the bus could have joined is tried.
        var guesses = new List<Following>();
        for (var i = 0; i < trail.Count; i++)
        {
            var point = trail[i].Point;
            var continued = new List<Following>();
            foreach (var guess in guesses)
            {
                var maxAdvance = options.MaxAdvanceMetres(trail[i].At - trail[i - 1].At);
                if (line.Continue(point, guess.Along, maxAdvance, options.FollowOffsetMetres) is not { } match)
                {
                    continue;
                }

                var next = guess with { Along = match.AlongMetres, Positions = guess.Positions + 1 };
                if (next.Positions >= options.FollowMinPositions && next.Along - next.JoinedAt >= options.FollowDistanceMetres)
                {
                    return true;
                }

                continued.Add(next);
            }

            foreach (var pass in line.PassesNear(point).Where(pass => pass.OffsetMetres <= options.FollowOffsetMetres))
            {
                if (continued.TrueForAll(guess => Math.Abs(guess.Along - pass.AlongMetres) > options.FollowOffsetMetres))
                {
                    continued.Add(new Following(pass.AlongMetres, pass.AlongMetres, 1));
                }
            }

            guesses = continued;
        }

        return false;
    }
}
