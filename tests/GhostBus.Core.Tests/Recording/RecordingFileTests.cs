using GhostBus.Core.Geo;
using GhostBus.Core.Recording;

namespace GhostBus.Core.Tests.Recording;

public sealed class RecordingFileTests : IDisposable
{
    private static readonly DateTimeOffset Eight = new(2026, 12, 9, 8, 0, 0, TimeSpan.Zero);

    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task Recording_round_trips_every_field()
    {
        FeedSnapshot[] original =
        [
            new(Eight, Succeeded: true,
            [
                new("bus1", new GeoPoint(53.8001, -1.5502), 270.5, Eight.AddSeconds(-4), "trip1", new DateOnly(2026, 12, 9)),
                new("bus2", new GeoPoint(53.8, -1.55), Bearing: null, Eight, TripId: null, ServiceDate: null),
            ]),
            new(Eight.AddSeconds(20), Succeeded: false, []),
        ];

        await RecordingFile.WriteAsync(_path, original.ToAsyncEnumerable());
        var copy = await RecordingFile.ReadAsync(_path).ToListAsync();

        Assert.Equal(original.Length, copy.Count);
        Assert.All(original.Zip(copy), pair =>
        {
            Assert.Equal((pair.First.TakenAt, pair.First.Succeeded), (pair.Second.TakenAt, pair.Second.Succeeded));
            Assert.Equal(pair.First.Positions, pair.Second.Positions);
        });
    }

    [Fact]
    public async Task Interrupted_recording_keeps_the_snapshots_already_taken()
    {
        await Assert.ThrowsAsync<OperationCanceledException>(() => RecordingFile.WriteAsync(_path, StopAfterTwo()));

        Assert.Equal(2, await RecordingFile.ReadAsync(_path).CountAsync());

        static async IAsyncEnumerable<FeedSnapshot> StopAfterTwo()
        {
            yield return new FeedSnapshot(Eight, true, []);
            yield return new FeedSnapshot(Eight.AddSeconds(20), true, []);
            await Task.Yield();
            throw new OperationCanceledException();
        }
    }
}
