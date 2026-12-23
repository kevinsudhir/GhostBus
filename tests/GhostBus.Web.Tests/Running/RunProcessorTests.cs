using GhostBus.Core.Detection;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.Running;
using GhostBus.Web.Tests.Data;
using GhostBus.Web.Timetables;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GhostBus.Web.Tests.Running;

[Collection(SharedDatabase.Name)]
public sealed class RunProcessorTests(DatabaseFixture server) : IAsyncLifetime
{
    private readonly InstantTime _time = new(new DateTimeOffset(2027, 2, 1, 12, 0, 0, TimeSpan.Zero));
    private DbContextOptions<GhostBusDb> _options = null!;
    private DemoData _data = null!;
    private int _versionId;

    public async Task InitializeAsync()
    {
        _options = await server.CreateDatabaseAsync();
        _data = await DemoData.CreateAsync();
        await using var db = new GhostBusDb(_options);
        var store = new TimetableStore(db, _time);
        await store.ImportAsync(_data.TimetablePath, new TrackingOptions().Area, DemoData.Date, DemoData.Date, CancellationToken.None);
        _versionId = (await store.LoadAsync(DemoData.Date, CancellationToken.None))!.VersionId;
    }

    public Task DisposeAsync()
    {
        _data.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Run_stores_positions_alerts_and_trip_results()
    {
        var run = await AddRunAsync();

        await ProcessAsync(run, speed: null);

        await using var db = new GhostBusDb(_options);
        Assert.Equal(
            [("city", TripCheckResult.StartedLate), ("city-later", TripCheckResult.Seen), ("school", TripCheckResult.NoSignOfBus)],
            (await db.TripStatuses.OrderBy(status => status.TripId).ToListAsync()).Select(status => (status.TripId, status.Result)));
        var ghost = await db.Alerts.SingleAsync(alert => alert.AlertId == "ghost:2026-12-23:school");
        Assert.Equal((AlertOutcome.NoSignOfBus, DemoData.Start.AddMinutes(50), DemoData.Start.AddMinutes(80)),
            (ghost.Outcome, ghost.RaisedAt, ghost.ClosedAt));
        Assert.True(await db.BusPositions.CountAsync(position => position.ReportedTripId == "city-later" && position.AlongMetres > 0) > 50);
        Assert.NotNull((await db.Runs.SingleAsync()).CompletedAt);
        Assert.Equal(1, (await db.DailyRouteSummaries.SingleAsync(summary => summary.RouteName == "S1")).Ghosts);
    }

    [Fact]
    public async Task Recording_gives_identical_stored_alerts_at_1x_and_60x()
    {
        var (slow, fast) = (await AddRunAsync(), await AddRunAsync());

        await ProcessAsync(slow, speed: 1);
        await ProcessAsync(fast, speed: 60);

        var expected = await DescribeAsync(slow);
        Assert.NotEmpty(expected);
        Assert.Equal(expected, await DescribeAsync(fast));
    }

    [Theory]
    [InlineData(60)] // While a possible ghost is open
    [InlineData(200)]
    public async Task Restart_mid_run_gives_the_same_result_as_never_stopping(int stopAfter)
    {
        var (whole, interrupted) = (await AddRunAsync(), await AddRunAsync());
        await ProcessAsync(whole, speed: null);

        using var stop = new CancellationTokenSource();
        var sink = new RecordingSink(sink =>
        {
            if (sink.Published.Count == stopAfter)
            {
                stop.Cancel();
            }
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessAsync(interrupted, speed: null, sink, stop.Token));
        await ProcessAsync(interrupted, speed: null);

        Assert.Equal(await DescribeAsync(whole), await DescribeAsync(interrupted));
    }

    [Fact]
    public async Task Restart_shows_the_restored_buses_and_alerts_straight_away()
    {
        var run = await AddRunAsync();
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessAsync(run, speed: null, new RecordingSink(sink =>
        {
            if (sink.Published.Count == 180)
            {
                stop.Cancel(); // 08:30, with a possible ghost open
            }
        }), stop.Token));

        var restarted = new RecordingSink();
        await ProcessAsync(run, speed: null, restarted);

        var begun = Assert.Single(restarted.Begun);
        Assert.True(begun.Buses > 0);
        Assert.True(begun.OpenAlerts > 0);
        AssertRecentMovement(begun.Recent, restarted.Published[0].At);
    }

    [Fact]
    public async Task Live_run_is_summarised_every_fifteen_minutes_and_not_only_at_the_end()
    {
        var run = await AddRunAsync(kind: RunKind.Live);
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessAsync(run, speed: null, new RecordingSink(sink =>
        {
            if (sink.Published.Count == 230)
            {
                stop.Cancel(); // 08:46, just after a summary and before the next
            }
        }), stop.Token));

        await using var db = new GhostBusDb(_options);
        var updates = (await db.DailyRouteSummaries.SingleAsync(summary => summary.RouteName == "49")).Updates;
        var stored = await db.BusPositions.CountAsync(position => position.RouteId == "r1" && position.DelaySeconds != null);
        Assert.InRange(updates, 1, stored - 1);
    }

    [Fact]
    public async Task Open_alert_that_is_not_recreated_after_a_restart_becomes_unclear()
    {
        var run = await AddRunAsync();
        await using (var db = new GhostBusDb(_options))
        {
            db.Alerts.Add(new AlertEntity
            {
                RunId = run,
                AlertId = "ghost:forgotten",
                Kind = AlertKind.PossibleGhost,
                Outcome = AlertOutcome.Open,
                RouteId = "r1",
                RouteName = "49",
                Message = "No sign of this bus",
                Location = new NetTopologySuite.Geometries.Point(-1.55, 53.8) { SRID = GhostBusDb.Wgs84 },
                RaisedAt = DemoData.Start,
                VehicleIds = [],
            });
            db.FeedSnapshots.Add(new FeedSnapshotEntity { RunId = run, TakenAt = DemoData.Start, Succeeded = true });
            await db.SaveChangesAsync();
        }

        await ProcessAsync(run, speed: null);

        await using var check = new GhostBusDb(_options);
        var alert = await check.Alerts.SingleAsync(alert => alert.AlertId == "ghost:forgotten");
        Assert.Equal((AlertOutcome.Unclear, DemoData.Start), (alert.Outcome, alert.ClosedAt));
    }

    [Fact]
    public async Task Nothing_is_shown_until_the_warm_up_is_over()
    {
        var visibleFrom = DemoData.Start + DemoData.WarmUp;
        var sink = new RecordingSink();

        await ProcessAsync(await AddRunAsync(visibleFrom), speed: null, sink);

        var begun = Assert.Single(sink.Begun);
        Assert.True(begun.Buses > 0);
        Assert.Equal(visibleFrom, sink.Published[0].At);
        AssertRecentMovement(begun.Recent, visibleFrom);
    }

    private static void AssertRecentMovement(IReadOnlyCollection<BusState> recent, DateTimeOffset firstShown)
    {
        Assert.Contains(recent.GroupBy(bus => bus.VehicleId), fixes => fixes.Count() > 1);
        var lastHidden = firstShown - TimeSpan.FromSeconds(20); // One update earlier
        Assert.All(recent, bus => Assert.InRange(bus.RecordedAt, lastHidden - RecentPositions.Window, lastHidden));
    }

    private async Task<Guid> AddRunAsync(DateTimeOffset? visibleFrom = null, RunKind kind = RunKind.Replay)
    {
        var run = new RunEntity
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            ServiceDate = DemoData.Date,
            StartedAt = _time.GetUtcNow(),
            VisibleFrom = visibleFrom ?? DemoData.Start,
            TimetableVersionId = _versionId,
        };
        await using var db = new GhostBusDb(_options);
        db.Runs.Add(run);
        await db.SaveChangesAsync();
        return run.Id;
    }

    private Task ProcessAsync(Guid run, double? speed, IUpdateSink? sink = null, CancellationToken ct = default) =>
        new RunProcessor(new TestDbFactory(_options), new TrackingOptions(), _time, NullLogger<RunProcessor>.Instance)
            .RunAsync(run, new RecordingPositionSource(_data.RecordingPath, speed, TimeSpan.Zero, _time), sink ?? new RecordingSink(), ct);

    private async Task<List<string>> DescribeAsync(Guid run)
    {
        await using var db = new GhostBusDb(_options);
        var alerts = await db.Alerts.Where(a => a.RunId == run).OrderBy(a => a.AlertId).ToListAsync();
        var statuses = await db.TripStatuses.Where(s => s.RunId == run).OrderBy(s => s.TripId).ToListAsync();
        var positions = await db.BusPositions.Where(p => p.RunId == run).OrderBy(p => p.VehicleId).ThenBy(p => p.RecordedAt).ToListAsync();
        return
        [
            .. alerts.Select(a => $"{a.AlertId} {a.Outcome} {a.Message} {a.RaisedAt:T} {a.ClosedAt:T} {a.Location} {string.Join('+', a.VehicleIds)}"),
            .. statuses.Select(s => $"{s.TripId} {s.Result} {s.At:T}"),
            .. positions.Select(p => $"{p.VehicleId} {p.RecordedAt:T} {p.Status} {p.DelaySeconds} {p.AlongMetres:F1}"),
        ];
    }
}
