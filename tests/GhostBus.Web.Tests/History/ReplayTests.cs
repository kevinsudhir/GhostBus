using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.History;
using GhostBus.Web.Live;
using GhostBus.Web.Running;
using GhostBus.Web.Tests.Data;
using GhostBus.Web.Tests.Live;
using GhostBus.Web.Tests.Running;
using GhostBus.Web.Timetables;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GhostBus.Web.Tests.History;

[Collection(SharedDatabase.Name)]
public sealed class ReplayTests(DatabaseFixture server) : IAsyncLifetime
{
    private static readonly DateTimeOffset VisibleFrom = DemoData.Start + DemoData.WarmUp; // 08:00

    private readonly InstantTime _time = new(new DateTimeOffset(2027, 2, 1, 12, 0, 0, TimeSpan.Zero));
    private DbContextOptions<GhostBusDb> _database = null!;
    private DemoData _data = null!;
    private TestApp _app = null!;
    private Guid _run;

    public async Task InitializeAsync()
    {
        _database = await server.CreateDatabaseAsync();
        _data = await DemoData.CreateAsync();
        await using var db = new GhostBusDb(_database);
        var store = new TimetableStore(db, _time);
        await store.ImportAsync(_data.TimetablePath, new TrackingOptions().Area, DemoData.Date, DemoData.Date, CancellationToken.None);
        _run = await AddRunAsync(RunKind.Replay, completed: false);
        await new RunProcessor(new TestDbFactory(_database), new TrackingOptions(), _time, NullLogger<RunProcessor>.Instance).RunAsync(
            _run, new RecordingPositionSource(_data.RecordingPath, null, TimeSpan.Zero, _time), new RecordingSink(), CancellationToken.None);
        _app = new TestApp(_database);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _data.Dispose();
    }

    [Fact]
    public async Task Only_finished_runs_are_listed_newest_first()
    {
        await AddRunAsync(RunKind.Live, completed: false);
        await AddRunAsync(RunKind.DemoLoop, completed: true);
        var newer = await AddRunAsync(RunKind.Live, completed: true, DemoData.Date.AddDays(1));

        var runs = await GetAsync<ReplayRunDto[]>("runs");

        Assert.Equal([newer, _run], runs.Select(run => run.Id));
        Assert.Equal((DemoData.Date, VisibleFrom.ToUnixTimeSeconds()), (runs[1].Date, runs[1].From));
        Assert.InRange(runs[1].To, DemoData.Start.AddMinutes(109).ToUnixTimeSeconds(), DemoData.Start.AddMinutes(110).ToUnixTimeSeconds());
    }

    [Fact]
    public async Task Alerts_include_the_timetable_of_a_ghost()
    {
        var alerts = await GetAsync<AlertDto[]>($"{_run}/alerts");

        var ghost = Assert.Single(alerts, alert => alert.Id == "ghost:2026-12-23:school");
        Assert.Equal(("possibleGhost", "noSignOfBus", "S1"), (ghost.Kind, ghost.Outcome, ghost.Route));
        Assert.Equal(DemoData.Start.AddMinutes(40).ToUnixTimeSeconds(), ghost.Ghost!.Schedule[0][0]); // 08:10
        Assert.Equal(DemoData.Start.AddMinutes(80).ToUnixTimeSeconds(), ghost.Ghost.Schedule[^1][0]); // 08:50
        Assert.True(ghost.Ghost.Schedule[^1][1] > 0);
        Assert.Equal(alerts.OrderBy(alert => alert.RaisedAt).Select(alert => alert.Id), alerts.Select(alert => alert.Id));
    }

    [Fact]
    public async Task Positions_start_with_the_last_one_before_so_buses_do_not_appear_suddenly()
    {
        var from = VisibleFrom.AddMinutes(30).ToUnixTimeSeconds() + 5; // Between two positions
        var series = await GetAsync<ReplaySeriesDto[]>($"{_run}/positions?from={from}&to={from + 300}");

        var bus = Assert.Single(series, s => s.Id == "bus-city-later");
        Assert.Equal("49", bus.Route);
        Assert.NotNull(bus.LineId);
        var times = bus.Points.Select(point => ((JsonElement)point[0]!).GetInt64()).ToList();
        Assert.InRange(times[0], from - 20, from - 1);
        Assert.InRange(times[1], from, from + 20);
        Assert.True(times[^1] < from + 300);
        Assert.Equal("onTime", ((JsonElement)bus.Points[0][4]!).GetString());
    }

    [Theory]
    [InlineData(0, 300, HttpStatusCode.OK)]
    [InlineData(0, 360, HttpStatusCode.BadRequest)]
    [InlineData(300, 0, HttpStatusCode.BadRequest)]
    public async Task Positions_are_limited_to_five_minutes(int from, int to, HttpStatusCode expected)
    {
        var start = VisibleFrom.ToUnixTimeSeconds();
        var response = await _app.CreateClient().GetAsync($"/api/replay/{_run}/positions?from={start + from}&to={start + to}");
        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("99999999999999", "100000000000009")]
    [InlineData("-9223372036854775808", "9223372036854775807")]
    [InlineData("0", "10")]
    public async Task Positions_outside_the_run_are_a_bad_request(string from, string to)
    {
        var response = await _app.CreateClient().GetAsync($"/api/replay/{_run}/positions?from={from}&to={to}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("alerts")]
    [InlineData("positions?from=0&to=10")]
    public async Task Unknown_run_returns_404(string address)
    {
        var response = await _app.CreateClient().GetAsync($"/api/replay/{Guid.NewGuid()}/{address}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<T> GetAsync<T>(string address) =>
        (await _app.CreateClient().GetFromJsonAsync<T>($"/api/replay/{address}"))!;

    private async Task<Guid> AddRunAsync(RunKind kind, bool completed, DateOnly? date = null)
    {
        await using var db = new GhostBusDb(_database);
        var run = new RunEntity
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            ServiceDate = date ?? DemoData.Date,
            StartedAt = _time.GetUtcNow(),
            VisibleFrom = VisibleFrom,
            CompletedAt = completed ? _time.GetUtcNow() : null,
            TimetableVersionId = await db.TimetableVersions.Select(version => version.Id).SingleAsync(),
        };
        db.Runs.Add(run);
        if (completed)
        {
            db.FeedSnapshots.Add(new FeedSnapshotEntity { RunId = run.Id, TakenAt = VisibleFrom.AddHours(1), Succeeded = true });
        }

        await db.SaveChangesAsync();
        return run.Id;
    }
}
