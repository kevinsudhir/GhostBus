using GhostBus.Core.Tracking;

namespace GhostBus.Web.Running;

/// <summary>
/// Where every bus was over the last two minutes. The map draws a minute behind, so a page that has just
/// opened needs this before it can show anything moving.
/// </summary>
internal sealed class RecentPositions
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    private readonly List<BusState> _positions = [];

    /// <summary>Oldest first for each bus.</summary>
    public IReadOnlyCollection<BusState> All => _positions;

    public void Add(IEnumerable<BusState> positions, DateTimeOffset now)
    {
        _positions.AddRange(positions);
        _positions.RemoveAll(position => position.RecordedAt < now - Window);
    }

    public void Remove(IReadOnlyCollection<string> vehicleIds) => _positions.RemoveAll(position => vehicleIds.Contains(position.VehicleId));

    public void Clear() => _positions.Clear();
}
