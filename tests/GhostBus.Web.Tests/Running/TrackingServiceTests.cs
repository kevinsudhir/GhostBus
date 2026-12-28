using GhostBus.Core.Recording;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;
using GhostBus.Web.Running;
using GhostBus.Web.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GhostBus.Web.Tests.Running;

[Collection(SharedDatabase.Name)]
public sealed class TrackingServiceTests(DatabaseFixture server) : IAsyncLifetime
{
    private readonly InstantTime _time = new(new DateTimeOffset(2027, 2, 1, 12, 0, 0, TimeSpan.Zero));
    private DbContextOptions<GhostBusDb> _options = null!;
    private DemoData _data = null!;

    public async Task InitializeAsync()
    {
        _options = await server.CreateDatabaseAsync();
        _data = await DemoData.CreateAsync();
    }

    public Task DisposeAsync()
    {
        _data.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Without_a_key_the_demo_prepares_a_replay_and_then_plays_the_recording()
    {
        var sink = await RunDemoUntilAsync(sink => sink.Published.Count == 3);

        var shown = Assert.Single(sink.Begun).Run;
        Assert.Equal((RunKind.DemoLoop, DemoData.Date, DemoData.Start + DemoData.WarmUp), (shown.Kind, shown.ServiceDate, shown.VisibleFrom));
        await using var db = new GhostBusDb(_options);
        var replay = await db.Runs.SingleAsync(run => run.Kind == RunKind.Replay);
        Assert.NotNull(replay.CompletedAt);
        Assert.True(await db.Alerts.AnyAsync(alert => alert.RunId == replay.Id));
    }

    [Fact]
    public async Task Demo_loop_is_cleared_when_it_restarts()
    {
        var sink = await RunDemoUntilAsync(sink => sink.Begun.Count == 2);

        Assert.NotEqual(sink.Begun[0].Run.Id, sink.Begun[1].Run.Id);
        await using var db = new GhostBusDb(_options);
        Assert.Equal(sink.Begun[1].Run.Id, (await db.Runs.SingleAsync(run => run.Kind == RunKind.DemoLoop)).Id);
        Assert.False(await db.BusPositions.AnyAsync(position => position.RunId == sink.Begun[0].Run.Id));
    }

    [Fact]
    public async Task Visitors_are_told_when_the_recording_ends_and_before_it_starts_again()
    {
        var sink = await RunDemoUntilAsync(sink => sink.Begun.Count == 2);

        Assert.Equal([1], sink.EndedAfter);
    }

    [Fact]
    public async Task Prepared_replay_is_used_again_the_next_time_the_application_starts()
    {
        await RunDemoUntilAsync(sink => sink.Published.Count == 1);
        var first = await ReplayIdAsync();

        await RunDemoUntilAsync(sink => sink.Published.Count == 1);

        Assert.Equal(first, await ReplayIdAsync());
    }

    [Fact]
    public async Task Replay_made_with_other_rules_is_prepared_again()
    {
        await RunDemoUntilAsync(sink => sink.Published.Count == 1);
        var first = await ReplayIdAsync();

        await RunDemoUntilAsync(sink => sink.Published.Count == 1, new TrackingOptions { LateAfter = TimeSpan.FromMinutes(6) });

        Assert.NotEqual(first, await ReplayIdAsync());
    }

    [Fact]
    public async Task Replay_of_another_recording_for_the_same_day_is_prepared_again()
    {
        await RunDemoUntilAsync(sink => sink.Published.Count == 1);
        var first = await ReplayIdAsync();
        var shorter = await RecordingFile.ReadAsync(_data.RecordingPath).SkipLast(1).ToListAsync();
        await RecordingFile.WriteAsync(_data.RecordingPath, shorter.ToAsyncEnumerable());

        await RunDemoUntilAsync(sink => sink.Published.Count == 1);

        Assert.NotEqual(first, await ReplayIdAsync());
    }

    [Fact]
    public async Task Unfinished_replay_is_prepared_again()
    {
        await RunDemoUntilAsync(sink => sink.Published.Count == 1);
        var first = await ReplayIdAsync();
        await using (var db = new GhostBusDb(_options))
        {
            await db.Runs.Where(run => run.Id == first).ExecuteUpdateAsync(run => run.SetProperty(r => r.CompletedAt, (DateTimeOffset?)null));
        }

        await RunDemoUntilAsync(sink => sink.Published.Count == 1);

        Assert.NotEqual(first, await ReplayIdAsync());
    }

    [Theory]
    [InlineData("2026-12-23T12:00Z", "2026-12-23", "2026-12-24T04:00Z")]
    [InlineData("2026-12-23T03:59Z", "2026-12-22", "2026-12-23T04:00Z")] // Night buses belong to the day before.
    [InlineData("2026-06-10T12:00Z", "2026-06-10", "2026-06-11T03:00Z")] // Summer time
    public void Live_day_runs_from_four_in_the_morning(string now, string expectedDate, string expectedEnd)
    {
        var (date, end) = TrackingService.LiveDayAt(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(expectedDate, $"{date:yyyy-MM-dd}");
        Assert.Equal(DateTimeOffset.Parse(expectedEnd, System.Globalization.CultureInfo.InvariantCulture), end);
    }

    private async Task<Guid> ReplayIdAsync()
    {
        await using var db = new GhostBusDb(_options);
        return (await db.Runs.SingleAsync(run => run.Kind == RunKind.Replay)).Id;
    }

    private async Task<RecordingSink> RunDemoUntilAsync(Func<RecordingSink, bool> isDone, TrackingOptions? options = null)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var reached = false;
        var sink = new RecordingSink(sink =>
        {
            if (isDone(sink))
            {
                reached = true;
                stop.Cancel();
            }
        });
        var factory = new TestDbFactory(_options);
        options ??= new TrackingOptions();
        var demo = new DemoOptions { RecordingPath = _data.RecordingPath, TimetablePath = _data.TimetablePath, WarmUp = DemoData.WarmUp };
        var service = new TrackingService(
            factory, new RunProcessor(factory, options, _time, NullLogger<RunProcessor>.Instance), sink,
            demo, options, _time, NullLogger<TrackingService>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(stop.Token));

        Assert.True(reached, "The demo did not get far enough.");
        return sink;
    }
}
