using GhostBus.Core;
using GhostBus.Core.Detection;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;

namespace GhostBus.Web.Running;

/// <summary>Receives results as they happen, to show to visitors.</summary>
public interface IUpdateSink
{
    /// <summary>Starts a new picture of the city, replacing any earlier one.</summary>
    /// <param name="recent">Positions from the two minutes before the first update, oldest first for each bus.</param>
    Task BeginAsync(
        RunEntity run,
        ITimetable timetable,
        IReadOnlyCollection<BusState> buses,
        IReadOnlyCollection<BusState> recent,
        IReadOnlyCollection<Alert> openAlerts,
        CancellationToken ct);

    Task PublishAsync(CityUpdate update, FeedProblem problem, CancellationToken ct);

    /// <summary>The recording is over. The last picture stays until the next run begins.</summary>
    Task EndRecordingAsync(CancellationToken ct);
}
