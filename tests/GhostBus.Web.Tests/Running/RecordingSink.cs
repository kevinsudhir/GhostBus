using GhostBus.Core;
using GhostBus.Core.Detection;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.Running;

namespace GhostBus.Web.Tests.Running;

/// <summary>Remembers everything that would have been shown to visitors.</summary>
internal sealed class RecordingSink(Action<RecordingSink>? onChange = null) : IUpdateSink
{
    public List<(RunEntity Run, int Buses, IReadOnlyCollection<BusState> Recent, int OpenAlerts)> Begun { get; } = [];

    public List<CityUpdate> Published { get; } = [];

    /// <summary>How many runs had begun each time a recording ended.</summary>
    public List<int> EndedAfter { get; } = [];

    public Task BeginAsync(
        RunEntity run,
        ITimetable timetable,
        IReadOnlyCollection<BusState> buses,
        IReadOnlyCollection<BusState> recent,
        IReadOnlyCollection<Alert> openAlerts,
        CancellationToken ct)
    {
        Begun.Add((run, buses.Count, [.. recent], openAlerts.Count));
        onChange?.Invoke(this);
        return Task.CompletedTask;
    }

    public Task PublishAsync(CityUpdate update, FeedProblem problem, CancellationToken ct)
    {
        Published.Add(update);
        onChange?.Invoke(this);
        return Task.CompletedTask;
    }

    public Task EndRecordingAsync(CancellationToken ct)
    {
        EndedAfter.Add(Begun.Count);
        return Task.CompletedTask;
    }
}
