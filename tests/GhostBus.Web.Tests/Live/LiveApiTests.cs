using System.Net;
using System.Net.Http.Json;
using System.Threading.Channels;
using GhostBus.Core;
using GhostBus.Core.Detection;
using GhostBus.Core.Recording;
using GhostBus.Core.Tests.Timetables;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.Live;
using GhostBus.Web.Running;
using GhostBus.Web.Tests.Data;
using GhostBus.Web.Timetables;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GhostBus.Web.Tests.Live;

[Collection(SharedDatabase.Name)]
public sealed class LiveApiTests(DatabaseFixture server) : IAsyncLifetime
{
    private static readonly DateOnly Date = new(2026, 12, 23);
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 8, 4, 0, TimeSpan.Zero);
    private static readonly HealthState Healthy = new(false, new HashSet<string>());

    private readonly GtfsZip _zip = new();
    private DbContextOptions<GhostBusDb> _database = null!;
    private TestApp _app = null!;
    private ITimetable _timetable = null!;
    private RunEntity _run = null!;

    private LiveState Live => _app.Services.GetRequiredService<LiveState>();

    private TripPlan City => _timetable.Find("city", Date, Now)!;

    public async Task InitializeAsync()
    {
        _database = await server.CreateDatabaseAsync();
        await using var db = new GhostBusDb(_database);
        var store = new TimetableStore(db, TimeProvider.System);
        await store.ImportAsync(_zip.Path, new TrackingOptions().Area, Date, Date, CancellationToken.None);
        (var version, _timetable) = (await store.LoadAsync(Date, CancellationToken.None))!;
        _run = new RunEntity
        {
            Id = Guid.NewGuid(),
            Kind = RunKind.DemoLoop,
            ServiceDate = Date,
            StartedAt = Now,
            VisibleFrom = Now,
            TimetableVersionId = version,
        };
        db.Runs.Add(_run);
        await db.SaveChangesAsync();
        _app = new TestApp(_database);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _zip.Dispose();
    }

    [Fact]
    public async Task Snapshot_then_updates_have_consecutive_numbers()
    {
        await Live.BeginAsync(_run, _timetable, [Bus("bus1", 200)], [], [], CancellationToken.None);
        await using var hub = _app.ConnectToHub();
        var updates = Channel.CreateUnbounded<LiveUpdateDto>();
        hub.On<LiveUpdateDto>("update", update => updates.Writer.TryWrite(update));
        await hub.StartAsync();

        var snapshot = await hub.InvokeAsync<LiveSnapshotDto>("GetSnapshot");
        await PublishAsync([Bus("bus1", 300)]);
        await PublishAsync([]);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var (first, second) = (await updates.Reader.ReadAsync(timeout.Token), await updates.Reader.ReadAsync(timeout.Token));
        Assert.Equal([snapshot.Seq + 1, snapshot.Seq + 2], new[] { first.Seq, second.Seq });
        Assert.Equal(["bus1"], first.Buses.Select(bus => bus.Id));
        Assert.Empty(second.Buses);
    }

    [Fact]
    public async Task Starting_a_new_run_skips_a_number_so_browsers_fetch_a_new_picture()
    {
        await Live.BeginAsync(_run, _timetable, [Bus("bus1", 200)], [], [], CancellationToken.None);
        var before = Live.Snapshot().Seq;

        await Live.BeginAsync(_run, _timetable, [Bus("bus2", 200)], [], [], CancellationToken.None);
        await PublishAsync([]);

        Assert.Equal(before + 2, Live.Snapshot().Seq);
        Assert.Equal(["bus2"], Live.Snapshot().Buses.Select(bus => bus.Id));
    }

    [Fact]
    public async Task Snapshot_describes_buses_and_leaves_out_ones_that_have_gone()
    {
        await Live.BeginAsync(_run, _timetable, [Bus("bus1", 200), Bus("bus2", 100)], [], [], CancellationToken.None);
        await PublishAsync([Bus("bus1", 500)], removed: ["bus2"]);

        var snapshot = Live.Snapshot();

        Assert.Equal((Now.ToUnixTimeSeconds(), "recorded", "Leeds"), (snapshot.At, snapshot.Mode, snapshot.City));
        Assert.Equal([-1.72, 53.73, -1.40, 53.90], snapshot.Bounds);
        var bus = Assert.Single(snapshot.Buses);
        Assert.Equal(("bus1", "r1", "49", "onTime", City.LineId), (bus.Id, bus.RouteId, bus.Route, bus.Status, bus.LineId));
        Assert.Equal(-30, bus.DelaySec!.Value, tolerance: 1.0);
        Assert.Equal(City.Line.PointAt(500).Lat, bus.Lat);
    }

    [Fact]
    public async Task Snapshot_includes_each_buss_last_two_minutes_so_it_can_move_straight_away()
    {
        BusState[] before = [Bus("bus1", 100, secondsAgo: 130), Bus("bus1", 200, secondsAgo: 60), Bus("bus2", 100, secondsAgo: 30)];
        await Live.BeginAsync(_run, _timetable, [Bus("bus1", 200, secondsAgo: 60)], before, [], CancellationToken.None);
        await PublishAsync([Bus("bus1", 300)], removed: ["bus2"]);

        var fixes = Assert.Single(Live.Snapshot().Recent);

        Assert.Equal("bus1", fixes.Key);
        Assert.Equal([(Now.ToUnixTimeSeconds() - 60, 200.0), (Now.ToUnixTimeSeconds(), 300.0)], fixes.Value.Select(fix => (fix.At, fix.Along!.Value)));
        Assert.All(fixes.Value, fix => Assert.Equal(City.LineId, fix.LineId));
    }

    [Fact]
    public async Task Snapshot_gives_the_time_now_and_not_only_the_time_of_the_last_update()
    {
        var time = new InstantTime(Now);
        var live = new LiveState(_app.Services.GetRequiredService<IHubContext<CityHub>>(), new CityOptions(), new TrackingOptions(), time);
        await live.PublishAsync(new CityUpdate(Now, [], [], [], [], Healthy), FeedProblem.None, CancellationToken.None);

        await Task.Delay(TimeSpan.FromSeconds(15), time);

        Assert.Equal((Now.ToUnixTimeSeconds(), Now.ToUnixTimeSeconds() + 15), (live.Snapshot().At, live.Snapshot().Now));
    }

    [Fact]
    public async Task Ghost_alert_includes_its_schedule_and_disappears_when_closed()
    {
        var ghost = new Alert("ghost:1", AlertKind.PossibleGhost, "r1", "49", "No sign of this bus", City.Line.PointAt(0), Now, null,
            AlertOutcome.Open, City.Key, []);
        await Live.BeginAsync(_run, _timetable, [], [], [ghost], CancellationToken.None);

        var alert = Assert.Single(Live.Snapshot().Alerts);
        Assert.Equal(("possibleGhost", "open", City.LineId), (alert.Kind, alert.Outcome, alert.Ghost!.LineId));
        Assert.Equal([City.Start.ToUnixTimeSeconds(), 0], alert.Ghost.Schedule[0]);
        Assert.Equal(3, alert.Ghost.Schedule.Length);

        await PublishAsync([], alerts: [ghost.Close(AlertOutcome.StartedLate, Now)]);
        Assert.Empty(Live.Snapshot().Alerts);
    }

    [Fact]
    public async Task When_the_recording_ends_the_buses_stay_and_visitors_are_told_it_starts_again()
    {
        await Live.BeginAsync(_run, _timetable, [Bus("bus1", 200)], [], [], CancellationToken.None);
        await PublishAsync([]);
        await using var hub = _app.ConnectToHub();
        var updates = Channel.CreateUnbounded<LiveUpdateDto>();
        hub.On<LiveUpdateDto>("update", update => updates.Writer.TryWrite(update));
        await hub.StartAsync();
        var before = await hub.InvokeAsync<LiveSnapshotDto>("GetSnapshot");

        await Live.EndRecordingAsync(CancellationToken.None);

        const string Notice = "The recording has ended. It starts again in a moment.";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var update = await updates.Reader.ReadAsync(timeout.Token);
        Assert.Equal((before.Seq + 1, before.At, Notice), (update.Seq, update.At, update.Notice));
        Assert.Equal(Notice, Live.Snapshot().Notice);
        Assert.Single(Live.Snapshot().Buses);

        await Live.BeginAsync(_run, _timetable, [Bus("bus1", 200)], [], [], CancellationToken.None);
        Assert.Null(Live.Snapshot().Notice);
    }

    [Theory]
    [InlineData(FeedProblem.KeyRejected, true, "op1", "The bus data key was not accepted. Check BODS_API_KEY.")]
    [InlineData(FeedProblem.Unavailable, true, "op1", "Live data has stopped arriving. Ghost bus checks are paused.")]
    [InlineData(FeedProblem.None, false, "op1", "Ghost bus checks are paused for some operators because of data gaps.")]
    [InlineData(FeedProblem.None, false, null, null)]
    public async Task Most_important_problem_is_explained(FeedProblem problem, bool feedPaused, string? pausedOperator, string? expected)
    {
        await Live.BeginAsync(_run, _timetable, [], [], [], CancellationToken.None);
        var health = new HealthState(feedPaused, pausedOperator is null ? [] : new HashSet<string> { pausedOperator });

        await Live.PublishAsync(new CityUpdate(Now, [], [], [], [], health), problem, CancellationToken.None);

        Assert.Equal(expected, Live.Snapshot().Notice);
    }

    [Theory]
    [InlineData("", "recorded")]
    [InlineData("a-key", "live")]
    public async Task Before_the_first_data_the_mode_is_known_and_visitors_are_asked_to_wait(string key, string mode)
    {
        await using var app = new TestApp(_database, ("BODS_API_KEY", key));

        var snapshot = app.Services.GetRequiredService<LiveState>().Snapshot();

        Assert.Equal((mode, "Getting the city ready. This can take a few minutes the first time."), (snapshot.Mode, snapshot.Notice));
    }

    [Fact]
    public async Task Line_has_points_and_distances_and_can_be_cached()
    {
        var response = await _app.CreateClient().GetAsync($"/api/lines/{City.LineId}");

        var line = await response.Content.ReadFromJsonAsync<LineDto>();
        Assert.Equal([-1.55, 53.8], line!.Points[0]); // Longitude first, as map libraries expect
        Assert.Equal(City.Line.CumulativeMetres, line.Metres);
        Assert.Equal(TimeSpan.FromDays(1), response.Headers.CacheControl!.MaxAge);
    }

    [Fact]
    public async Task Line_is_read_from_the_database_once_however_many_visitors_ask_for_it()
    {
        var client = _app.CreateClient();
        var first = await client.GetStringAsync($"/api/lines/{City.LineId}");
        await using (var db = new GhostBusDb(_database))
        {
            await db.RouteLines.ExecuteDeleteAsync();
        }

        // Adding something to the address must not get around it.
        Assert.Equal(first, await client.GetStringAsync($"/api/lines/{City.LineId}?visitor=2"));
    }

    [Fact]
    public async Task Bus_detail_has_next_stops_and_a_recent_trail()
    {
        await Live.BeginAsync(_run, _timetable, [Bus("bus1", 300)], [], [], CancellationToken.None);
        await using (var db = new GhostBusDb(_database))
        {
            foreach (var (minutesAgo, along) in new[] { (11, 0.0), (5, 100.0), (0, 300.0) })
            {
                var bus = Bus("bus1", along) with { RecordedAt = Now.AddMinutes(-minutesAgo) };
                var snapshot = new FeedSnapshot(bus.RecordedAt, true, [new RawPosition("bus1", bus.Point, null, bus.RecordedAt, "city", Date)]);
                await BusPositionWriter.WriteAsync(db, _run.Id, snapshot, [bus], CancellationToken.None);
            }
        }

        var detail = await _app.CreateClient().GetFromJsonAsync<BusDetailDto>("/api/buses/bus1");

        Assert.Equal(("bus1", "North Road"), (detail!.Bus.Id, detail.Headsign));
        Assert.Equal(["Mid Street, stop B", "North Road"], detail.NextStops.Select(stop => stop.Name));
        Assert.Equal(City.End.ToUnixTimeSeconds(), detail.NextStops[^1].Due);
        Assert.Equal(2, detail.Trail.Length); // Ten minutes only
        Assert.Equal([-1.55, City.Line.PointAt(100).Lat, Now.AddMinutes(-5).ToUnixTimeSeconds()], detail.Trail[0]);
    }

    [Fact]
    public async Task Stops_are_found_by_name()
    {
        await Live.BeginAsync(_run, _timetable, [], [], [], CancellationToken.None);

        var found = await _app.CreateClient().GetFromJsonAsync<StopSearchDto>("/api/stops?search=mid%20st");

        Assert.Equal(1, found!.Total);
        var stop = Assert.Single(found.Stops);
        Assert.Equal(("s2", "Mid Street, stop B", 53.805, -1.55, "North Road"), (stop.Id, stop.Name, stop.Lat, stop.Lon, stop.Towards));
        Assert.Equal(["49"], stop.Routes);
    }

    [Fact]
    public async Task Stop_lists_its_next_buses_with_how_they_are_running()
    {
        await Live.BeginAsync(_run, _timetable, [], [], [], CancellationToken.None);
        await PublishAsync([Bus("bus1", 300)]);

        var board = await _app.CreateClient().GetFromJsonAsync<StopBoardDto>("/api/stops/s2");

        var departure = Assert.Single(board!.Departures);
        Assert.Equal(("city", "49", "North Road", "bus1"), (departure.TripId, departure.Route, departure.Headsign, departure.BusId));
        Assert.Equal(Now.AddMinutes(1).ToUnixTimeSeconds(), departure.Due);
        Assert.InRange(departure.Expected!.Value - departure.Due, 60, 120); // It is a little behind, which still counts as on time.
        Assert.Equal(("onTime", null), (departure.Status, departure.AlertId));
    }

    [Fact]
    public async Task Stop_points_to_the_alert_about_a_missing_bus()
    {
        var ghost = new Alert("ghost:1", AlertKind.PossibleGhost, "r1", "49", "No sign of this bus", City.Line.PointAt(0), Now, null,
            AlertOutcome.Open, City.Key, []);
        await Live.BeginAsync(_run, _timetable, [], [], [], CancellationToken.None);
        await PublishAsync([], alerts: [ghost]);

        var board = await _app.CreateClient().GetFromJsonAsync<StopBoardDto>("/api/stops/s2");

        var departure = Assert.Single(board!.Departures);
        Assert.Equal((null, null, "ghost:1"), (departure.Expected, departure.BusId, departure.AlertId));
    }

    [Fact]
    public async Task Before_the_first_data_there_are_no_stops()
    {
        var client = _app.CreateClient();

        Assert.Equal(0, (await client.GetFromJsonAsync<StopSearchDto>("/api/stops?search=mid"))!.Total);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/stops/s2")).StatusCode);
    }

    [Theory]
    [InlineData("/api/buses/unknown")]
    [InlineData("/api/stops/unknown")]
    [InlineData("/api/lines/unknown")]
    [InlineData("/api/nothing-here")]
    public async Task Unknown_things_return_404_with_problem_details(string address)
    {
        var response = await _app.CreateClient().GetAsync(address);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(404, (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Status);
    }

    [Fact]
    public async Task Unexpected_error_returns_problem_details_without_internal_details()
    {
        await using (var db = new GhostBusDb(_database))
        {
            await db.Database.ExecuteSqlRawAsync("DROP TABLE \"RouteLines\"");
        }

        var response = await _app.CreateClient().GetAsync("/api/lines/anything");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"status\":500", body, StringComparison.Ordinal);
        Assert.DoesNotContain("RouteLines", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Too_many_requests_returns_429()
    {
        var client = _app.CreateClient();
        for (var i = 0; i < 100; i++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/buses/unknown")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/buses/unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Behind_a_proxy_each_visitor_has_their_own_limit()
    {
        await using var app = new TestApp(_database, ("Hosting:VisitorAddressHeader", "X-Real-IP"));
        var (busy, other) = (VisitorFrom(app, "203.0.113.1"), VisitorFrom(app, "203.0.113.2"));
        for (var i = 0; i < 100; i++)
        {
            await busy.GetAsync("/api/buses/unknown");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await busy.GetAsync("/api/buses/unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync("/api/buses/unknown")).StatusCode);
    }

    [Fact]
    public async Task Without_a_proxy_a_visitor_cannot_avoid_the_limit_by_naming_another_address()
    {
        for (var i = 0; i < 100; i++)
        {
            await VisitorFrom(_app, $"203.0.113.{i}").GetAsync("/api/buses/unknown");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await VisitorFrom(_app, "203.0.113.200").GetAsync("/api/buses/unknown")).StatusCode);
    }

    [Fact]
    public async Task A_visitor_can_open_only_so_many_maps_at_once()
    {
        await using var app = new TestApp(_database, ("Hosting:VisitorAddressHeader", "X-Real-IP"));
        var open = new List<HubConnection>();
        try
        {
            for (var i = 0; i < 20; i++)
            {
                open.Add(app.ConnectToHub("203.0.113.1"));
                await open[^1].StartAsync();
            }

            await using var oneTooMany = app.ConnectToHub("203.0.113.1");
            await Assert.ThrowsAsync<AggregateException>(() => oneTooMany.StartAsync());
            await using var someoneElse = app.ConnectToHub("203.0.113.2");
            await someoneElse.StartAsync();

            // Closing one makes room again.
            await open[0].DisposeAsync();
            await using var next = app.ConnectToHub("203.0.113.1");
            await StartWhenThereIsRoomAsync(next);
        }
        finally
        {
            foreach (var hub in open)
            {
                await hub.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task A_map_that_keeps_asking_for_the_whole_picture_is_disconnected()
    {
        await using var greedy = _app.ConnectToHub();
        await using var other = _app.ConnectToHub();
        var closed = new TaskCompletionSource();
        greedy.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };
        await greedy.StartAsync();
        await other.StartAsync();
        for (var i = 0; i < 10; i++)
        {
            await greedy.InvokeAsync<LiveSnapshotDto>("GetSnapshot");
        }

        await Assert.ThrowsAnyAsync<Exception>(() => greedy.InvokeAsync<LiveSnapshotDto>("GetSnapshot"));
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await other.InvokeAsync<LiveSnapshotDto>("GetSnapshot");
    }

    [Fact]
    public async Task A_recording_only_site_ignores_a_key()
    {
        await using var app = new TestApp(_database, ("Hosting:RecordingOnly", "true"), ("BODS_API_KEY", "a-key"));

        Assert.Equal("recorded", app.Services.GetRequiredService<LiveState>().Snapshot().Mode);
        Assert.Null(app.Services.GetService<BodsClient>());
    }

    [Fact]
    public async Task A_first_visit_can_load_every_route_line_at_once()
    {
        var client = _app.CreateClient();
        for (var i = 0; i < 400; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/lines/{City.LineId}")).StatusCode);
        }
    }

    [Theory]
    [InlineData("Tracking:BunchDistanceMetres", "-1", "BunchDistanceMetres")]
    [InlineData("Tracking:Area:MinLat", "60", "Area")]
    [InlineData("City:TimetableRegion", "", "TimetableRegion")]
    public async Task Invalid_settings_stop_the_application_with_a_clear_message(string key, string value, string expected)
    {
        await using var app = new TestApp(_database, (key, value));

        var error = Assert.Throws<OptionsValidationException>(() => app.CreateClient());

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Settings_can_be_changed_without_changing_code()
    {
        await using var app = new TestApp(_database, ("Tracking:LateAfter", "00:07:00"), ("City:Name", "Bristol"));

        Assert.Equal(TimeSpan.FromMinutes(7), app.Services.GetRequiredService<TrackingOptions>().LateAfter);
        Assert.Equal("Bristol", app.Services.GetRequiredService<LiveState>().Snapshot().City);
    }

    [Fact]
    public async Task Api_is_documented()
    {
        var document = await _app.CreateClient().GetStringAsync("/openapi/v1.json");

        Assert.Contains("/api/buses/{id}", document, StringComparison.Ordinal);
    }

    /// <summary>Tries again like a browser does, because the server notices a moment later that a map has closed.</summary>
    private static async Task StartWhenThereIsRoomAsync(HubConnection hub)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await hub.StartAsync();
                return;
            }
            catch (AggregateException) when (attempt < 50)
            {
                await Task.Delay(100);
            }
        }
    }

    private static HttpClient VisitorFrom(TestApp app, string address)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Real-IP", address);
        return client;
    }

    private Task PublishAsync(BusState[] changed, string[]? removed = null, Alert[]? alerts = null) => Live.PublishAsync(
        new CityUpdate(Now, changed, removed ?? [], alerts ?? [], [], Healthy), FeedProblem.None, CancellationToken.None);

    private BusState Bus(string id, double along, int secondsAgo = 0)
    {
        var at = Now.AddSeconds(-secondsAgo);
        var delay = at - City.DueAt(along);
        return new BusState(id, City.Line.PointAt(along), 0, at, City, along, new DelayCalculator(new TrackingOptions()).StatusFor(delay), delay);
    }
}
