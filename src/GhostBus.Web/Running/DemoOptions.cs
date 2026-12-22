namespace GhostBus.Web.Running;

/// <summary>The recording used when there is no key for live data.</summary>
public sealed record DemoOptions
{
    public string RecordingPath { get; init; } = "data/demo/positions.jsonl.gz";

    public string TimetablePath { get; init; } = "data/demo/timetable.zip";

    /// <summary>The first part of the recording, which prepares the tracker and is not shown.</summary>
    public TimeSpan WarmUp { get; init; } = TimeSpan.FromMinutes(30);
}
