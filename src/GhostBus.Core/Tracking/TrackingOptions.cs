using GhostBus.Core.Geo;

namespace GhostBus.Core.Tracking;

/// <summary>Every limit used to judge buses, in one place. The defaults suit Leeds.</summary>
public sealed record TrackingOptions
{
    /// <summary>The part of the map that is tracked.</summary>
    public CityArea Area { get; init; } = new(53.73, -1.72, 53.90, -1.40);

    // Accepting a position

    public TimeSpan MaxAge { get; init; } = TimeSpan.FromMinutes(5);

    public TimeSpan MaxFuture { get; init; } = TimeSpan.FromMinutes(1);

    public double MaxSpeedKmh { get; init; } = 120;

    // Following a trip

    /// <summary>How long a bus stays on its trip after its trip ID disappears.</summary>
    public TimeSpan KeepTripFor { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>A bus this close to its first or last stop counts as being there.</summary>
    public double AtTerminusMetres { get; init; } = 100;

    public double OffRouteMetres { get; init; } = 200;

    // Judging lateness

    public TimeSpan EarlyAfter { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan LateAfter { get; init; } = TimeSpan.FromMinutes(5);

    public TimeSpan VeryLateAfter { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>A bus further behind than this is probably reporting the wrong trip.</summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromMinutes(60);

    /// <summary>A bus further ahead than this is probably reporting the wrong trip.</summary>
    public TimeSpan MaxEarly { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>How far back under the limit a very late bus must get before its alert closes.</summary>
    public TimeSpan VeryLateMargin { get; init; } = TimeSpan.FromMinutes(1);

    // Buses that stop reporting

    public TimeSpan FadeAfter { get; init; } = TimeSpan.FromMinutes(2);

    public TimeSpan RemoveAfter { get; init; } = TimeSpan.FromMinutes(5);

    // Bunching

    public double BunchDistanceMetres { get; init; } = 300;

    public TimeSpan BunchDuration { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>How long two bunched buses must be apart before the alert closes.</summary>
    public TimeSpan BunchApartFor { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Buses planned closer together than this are expected to be near each other.</summary>
    public TimeSpan BunchMinPlannedGap { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Buses queue near the ends of a route, so bunching is ignored there.</summary>
    public double RouteEndMetres { get; init; } = 500;

    // Possible ghost buses

    /// <summary>How long after its planned start a trip is checked.</summary>
    public TimeSpan GhostWait { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>How long before its planned start a bus may already have been seen on the trip.</summary>
    public TimeSpan GhostLookBack { get; init; } = TimeSpan.FromMinutes(15);

    public double FollowOffsetMetres { get; init; } = 50;

    public double FollowDistanceMetres { get; init; } = 500;

    public int FollowMinPositions { get; init; } = 3;

    // Pausing ghost checks when the data looks unreliable

    public TimeSpan FeedPauseAfter { get; init; } = TimeSpan.FromMinutes(2);

    public TimeSpan OperatorWindow { get; init; } = TimeSpan.FromMinutes(30);

    public double OperatorMinShare { get; init; } = 0.5;

    public int OperatorMinTrips { get; init; } = 4;

    /// <summary>The furthest a bus could have travelled, with some allowance for GPS error.</summary>
    internal double MaxAdvanceMetres(TimeSpan elapsed) => (MaxSpeedKmh * 1000 * elapsed.TotalHours) + OffRouteMetres;
}
