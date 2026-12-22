using System.Net;
using GhostBus.Core.Recording;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using Google.Protobuf;
using TransitRealtime;

namespace GhostBus.Web.Tests.Collection;

public sealed class PositionSourceTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 23, 7, 30, 0, TimeSpan.Zero);

    private readonly InstantTime _time = new(new DateTimeOffset(2027, 2, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Theory]
    [InlineData(1, 20)]
    [InlineData(5, 4)]
    public async Task Recording_plays_at_the_chosen_speed(double speed, double secondsBetween)
    {
        var results = await PlayAsync(snapshots: 4, speed, warmUp: TimeSpan.Zero);

        Assert.Equal([0, 20, 40, 60], results.Select(result => (result.Snapshot.TakenAt - Start).TotalSeconds));
        Assert.Equal(Enumerable.Repeat(secondsBetween, 3), _time.Waits.Select(wait => wait.TotalSeconds));
    }

    [Fact]
    public async Task Recording_without_a_speed_never_waits()
    {
        Assert.Equal(4, (await PlayAsync(snapshots: 4, speed: null, TimeSpan.Zero)).Count);
        Assert.Empty(_time.Waits);
    }

    [Fact]
    public async Task Warm_up_plays_without_waiting()
    {
        Assert.Equal(6, (await PlayAsync(snapshots: 6, speed: 1, warmUp: TimeSpan.FromSeconds(60))).Count);
        Assert.Equal([20, 20], _time.Waits.Select(wait => wait.TotalSeconds)); // Only the last two are after the warm-up.
    }

    [Fact]
    public async Task Live_data_is_requested_every_twenty_seconds_until_the_end()
    {
        var results = await CollectAsync(_ => Feed(), minutes: 1);

        Assert.All(results, result => Assert.True(result.Snapshot.Succeeded));
        Assert.Equal([20, 20, 20], _time.Waits.Select(wait => wait.TotalSeconds));
    }

    [Fact]
    public async Task Failed_requests_wait_longer_each_time_and_recover()
    {
        var results = await CollectAsync(request => request <= 5 ? new HttpResponseMessage(HttpStatusCode.BadGateway) : Feed(), minutes: 7);

        Assert.Equal([20, 40, 80, 120, 120, 20, 20], _time.Waits.Select(wait => wait.TotalSeconds));
        Assert.Equal([false, false, false, false, false, true, true], results.Select(result => result.Snapshot.Succeeded));
        Assert.All(results.Take(5), result => Assert.Equal(FeedProblem.Unavailable, result.Problem));
    }

    private async Task<List<FeedResult>> PlayAsync(int snapshots, double? speed, TimeSpan warmUp)
    {
        var recording = Enumerable.Range(0, snapshots).Select(i => new FeedSnapshot(Start.AddSeconds(i * 20), true, []));
        await RecordingFile.WriteAsync(_path, recording.ToAsyncEnumerable());
        return await new RecordingPositionSource(_path, speed, warmUp, _time).ReadAsync(CancellationToken.None).ToListAsync();
    }

    private async Task<List<FeedResult>> CollectAsync(Func<int, HttpResponseMessage> respond, int minutes)
    {
        var requests = 0;
        var http = new HttpClient(new StubHandler(_ => respond(++requests))) { BaseAddress = BodsClient.BaseAddress };
        var source = new BodsPositionSource(
            new BodsClient(http, "key"), new TrackingOptions().Area, until: _time.GetUtcNow().AddMinutes(minutes), _time);
        return await source.ReadAsync(CancellationToken.None).ToListAsync();
    }

    private static HttpResponseMessage Feed() => new(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(new FeedMessage { Header = new FeedHeader { GtfsRealtimeVersion = "2.0" } }.ToByteArray()),
    };
}
