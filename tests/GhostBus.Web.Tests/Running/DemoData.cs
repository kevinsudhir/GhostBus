using GhostBus.Core.Recording;
using GhostBus.Core.Tests.Timetables;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Web.Tests.Running;

/// <summary>
/// A small timetable and a matching recording from 07:30 to 09:20. One bus starts 20 minutes late, and one
/// never runs.
/// </summary>
internal sealed class DemoData : IDisposable
{
    public static readonly DateOnly Date = new(2026, 12, 23);
    public static readonly DateTimeOffset Start = new(2026, 12, 23, 7, 30, 0, TimeSpan.Zero);
    public static readonly TimeSpan WarmUp = TimeSpan.FromMinutes(30);

    private readonly GtfsZip _zip = new(("stop_times.txt",
        "trip_id,arrival_time,departure_time,stop_id,stop_sequence\n" +
        "city,08:00:00,08:00:00,s1,1\ncity,08:40:00,08:40:00,s3,2\n" +
        "school,08:10:00,08:10:00,s1,1\nschool,08:50:00,08:50:00,s3,2\n" +
        "city-later,08:20:00,08:20:00,s1,1\ncity-later,09:00:00,09:00:00,s3,2\n" +
        "through,07:00:00,07:00:00,south,1\nthrough,08:30:00,08:30:00,s1,2\nthrough,10:00:00,10:00:00,s3,3\n"));

    public string TimetablePath => _zip.Path;

    public string RecordingPath => _zip.PathTo("demo.recording.jsonl.gz");

    public static async Task<DemoData> CreateAsync()
    {
        var data = new DemoData();
        await RecordingFile.WriteAsync(data.RecordingPath, data.Snapshots().ToAsyncEnumerable());
        return data;
    }

    public void Dispose() => _zip.Dispose();

    private IEnumerable<FeedSnapshot> Snapshots()
    {
        // The through service comes from outside the city, so it is moved along a city street here.
        var trips = GtfsReader.Read(TimetablePath, new TrackingOptions().Area, Date, Date).Trips;
        TripScript[] scripts = [new("city", Delay: TimeSpan.FromMinutes(20)), new("school", NeverRuns: true)];
        return SyntheticRecording.Create(trips, scripts, Start, Start.AddMinutes(110), TimeSpan.FromSeconds(20));
    }
}
