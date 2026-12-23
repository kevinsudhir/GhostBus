using System.Net;
using System.Net.Http.Json;
using GhostBus.Core.Detection;
using GhostBus.Core.Tests.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;
using GhostBus.Web.History;
using GhostBus.Web.Tests.Data;
using GhostBus.Web.Tests.Live;
using GhostBus.Web.Timetables;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace GhostBus.Web.Tests.History;

/// <summary>Route r1 is the 49, and route school-bus is the S1.</summary>
[Collection(SharedDatabase.Name)]
public sealed class DailySummaryTests(DatabaseFixture server) : IAsyncLifetime
{
    private static readonly DateOnly Date = new(2026, 12, 23);
    private static readonly DateTimeOffset Eight = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);

    private readonly GtfsZip _zip = new();
    private DbContextOptions<GhostBusDb> _database = null!;
    private TestApp _app = null!;
    private Guid _run;
    private int _nextPosition;

    public async Task InitializeAsync()
    {
        _database = await server.CreateDatabaseAsync();
        await using var db = new GhostBusDb(_database);
        await new TimetableStore(db, TimeProvider.System).ImportAsync(
            _zip.Path, new TrackingOptions().Area, Date, Date, CancellationToken.None);
        _run = await AddRunAsync(RunKind.Live, Eight);
        _app = new TestApp(_database);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _zip.Dispose();
    }

    [Fact]
    public async Task On_time_share_counts_only_matched_updates_on_the_route()
    {
        await AddPositionsAsync("r1", BusStatus.OnTime, count: 15, delay: 60);
        await AddPositionsAsync("r1", BusStatus.Late, count: 4, delay: 400);
        await AddPositionsAsync("r1", BusStatus.Early, count: 1, delay: -90);
        await AddPositionsAsync("r1", BusStatus.OffRoute, count: 9, delay: null);
        await AddPositionsAsync(null, BusStatus.NotMatched, count: 9, delay: null);

        var day = await BuildAndGetDayAsync("r1");

        Assert.Equal(("49", 0.75), (day.Route, day.OnTimeShare));
    }

    [Theory]
    [InlineData(19, false)]
    [InlineData(20, true)]
    public async Task A_route_with_few_updates_has_no_share(int updates, bool hasShare)
    {
        await AddPositionsAsync("r1", BusStatus.Late, updates, delay: 400);

        Assert.Equal(hasShare ? 0 : null, (await BuildAndGetDayAsync("r1")).OnTimeShare);
    }

    [Fact]
    public async Task Median_delay_is_given_for_each_quarter_of_an_hour_with_gaps_left_empty()
    {
        await AddPositionsAsync("r1", BusStatus.OnTime, count: 1, delay: 60, minute: 0);
        await AddPositionsAsync("r1", BusStatus.OnTime, count: 1, delay: 120, minute: 10);
        await AddPositionsAsync("r1", BusStatus.VeryLate, count: 1, delay: 3000, minute: 14);
        await AddPositionsAsync("r1", BusStatus.Early, count: 1, delay: -80, minute: 31);

        var day = await BuildAndGetDayAsync("r1");

        Assert.Equal(
            [(Eight.ToUnixTimeSeconds(), 120), (Eight.AddMinutes(15).ToUnixTimeSeconds(), null), (Eight.AddMinutes(30).ToUnixTimeSeconds(), -80)],
            day.Quarters.Select(quarter => (quarter.At, quarter.MedianDelaySec)));
    }

    [Fact]
    public async Task Unclear_trips_are_counted_separately_and_never_as_ghosts()
    {
        await AddTripAsync("r1", TripCheckResult.PossibleGhost, minute: 20);
        await AddTripAsync("r1", TripCheckResult.NoSignOfBus, minute: 5);
        await AddTripAsync("r1", TripCheckResult.Unclear, minute: 6);
        await AddTripAsync("r1", TripCheckResult.StartedLate, minute: 7);
        await AddTripAsync("r1", TripCheckResult.Seen, minute: 8);

        var day = await BuildAndGetDayAsync("r1");

        Assert.Equal(1, day.UnclearTrips);
        Assert.Equal(
            [(Eight.AddMinutes(5).ToUnixTimeSeconds(), "noSignOfBus"), (Eight.AddMinutes(20).ToUnixTimeSeconds(), "possibleGhost")],
            day.Ghosts.Select(ghost => (ghost.Due, ghost.Result)));
    }

    [Fact]
    public async Task Bunching_is_listed_with_its_times()
    {
        await using (var db = new GhostBusDb(_database))
        {
            db.Alerts.Add(BunchingAlert("r1", minute: 10));
            db.Alerts.Add(BunchingAlert("school-bus", minute: 12));
            await db.SaveChangesAsync();
        }

        await AddPositionsAsync("r1", BusStatus.OnTime, count: 1, delay: 0);
        var bunch = Assert.Single((await BuildAndGetDayAsync("r1")).Bunching);

        Assert.Equal((Eight.AddMinutes(10).ToUnixTimeSeconds(), Eight.AddMinutes(16).ToUnixTimeSeconds()), (bunch.From, bunch.To));
    }

    [Fact]
    public async Task Problem_routes_are_ordered_by_ghosts_and_then_by_lowest_share()
    {
        await AddPositionsAsync("r1", BusStatus.Late, count: 30, delay: 400);
        await AddPositionsAsync("r3", BusStatus.OnTime, count: 30, delay: 0);
        await AddTripAsync("school-bus", TripCheckResult.NoSignOfBus, minute: 5);
        await BuildAsync(_run);

        var problems = await GetAsync<ProblemRoutesDto>("problems");

        Assert.Equal(Date, problems.Date);
        Assert.Equal(
            [("S1", 1, null), ("49", 0, 0.0), ("Coast Link", 0, 1.0)],
            problems.Routes.Select(route => (route.Route, route.Ghosts, route.OnTimeShare)));
    }

    [Fact]
    public async Task Building_again_replaces_the_earlier_summary()
    {
        await AddPositionsAsync("r1", BusStatus.OnTime, count: 20, delay: 0);
        await BuildAsync(_run);
        await AddPositionsAsync("r1", BusStatus.Late, count: 20, delay: 400);

        Assert.Equal(0.5, (await BuildAndGetDayAsync("r1")).OnTimeShare);
    }

    [Fact]
    public async Task Warm_up_is_left_out()
    {
        var run = await AddRunAsync(RunKind.Replay, visibleFrom: Eight.AddMinutes(30), startedAt: Eight.AddDays(1));
        await AddPositionsAsync("r1", BusStatus.Late, count: 20, delay: 400, minute: 0, run: run);
        await AddPositionsAsync("r1", BusStatus.OnTime, count: 20, delay: 0, minute: 30, run: run);
        await BuildAsync(run);

        Assert.Equal(1, (await GetAsync<RouteDayDto>($"r1/days/{Date:yyyy-MM-dd}")).OnTimeShare); // The newer run of the day
    }

    [Theory]
    [InlineData("r1/days/2020-01-01")]
    [InlineData("unknown/days/2026-12-23")]
    [InlineData("problems?date=2020-01-01")]
    public async Task Days_and_routes_without_data_return_404(string address)
    {
        await AddPositionsAsync("r1", BusStatus.OnTime, count: 1, delay: 0);
        await BuildAsync(_run);

        Assert.Equal(HttpStatusCode.NotFound, (await _app.CreateClient().GetAsync($"/api/routes/{address}")).StatusCode);
    }

    [Fact]
    public async Task Before_any_summary_the_problem_list_is_empty()
    {
        var problems = await GetAsync<ProblemRoutesDto>("problems");

        Assert.Null(problems.Date);
        Assert.Empty(problems.Routes);
    }

    private async Task<RouteDayDto> BuildAndGetDayAsync(string routeId)
    {
        await BuildAsync(_run);
        return await GetAsync<RouteDayDto>($"{routeId}/days/{Date:yyyy-MM-dd}");
    }

    private async Task BuildAsync(Guid run)
    {
        await using var db = new GhostBusDb(_database);
        await DailySummaryBuilder.BuildAsync(db, run, CancellationToken.None);
    }

    private async Task<T> GetAsync<T>(string address) =>
        (await _app.CreateClient().GetFromJsonAsync<T>($"/api/routes/{address}"))!;

    private async Task<Guid> AddRunAsync(RunKind kind, DateTimeOffset visibleFrom, DateTimeOffset? startedAt = null)
    {
        await using var db = new GhostBusDb(_database);
        var run = new RunEntity
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            ServiceDate = Date,
            StartedAt = startedAt ?? Eight,
            VisibleFrom = visibleFrom,
            TimetableVersionId = await db.TimetableVersions.Select(version => version.Id).SingleAsync(),
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();
        return run.Id;
    }

    private async Task AddPositionsAsync(string? routeId, BusStatus status, int count, int? delay, int minute = 0, Guid? run = null)
    {
        await using var db = new GhostBusDb(_database);
        for (var i = 0; i < count; i++)
        {
            db.BusPositions.Add(new BusPositionEntity
            {
                RunId = run ?? _run,
                VehicleId = $"bus{_nextPosition++}",
                RecordedAt = Eight.AddMinutes(minute),
                SnapshotAt = Eight.AddMinutes(minute),
                Location = new Point(-1.55, 53.8) { SRID = GhostBusDb.Wgs84 },
                RouteId = routeId,
                Status = status,
                DelaySeconds = delay,
            });
        }

        await db.SaveChangesAsync();
    }

    private async Task AddTripAsync(string routeId, TripCheckResult result, int minute)
    {
        await using var db = new GhostBusDb(_database);
        db.TripStatuses.Add(new TripStatusEntity
        {
            RunId = _run,
            TripId = $"trip{minute}",
            ServiceDate = Date,
            RouteId = routeId,
            StartsAt = Eight.AddMinutes(minute),
            Result = result,
            At = Eight.AddMinutes(minute + 10),
        });
        await db.SaveChangesAsync();
    }

    private AlertEntity BunchingAlert(string routeId, int minute) => new()
    {
        RunId = _run,
        AlertId = $"bunch:{routeId}",
        Kind = AlertKind.Bunching,
        Outcome = AlertOutcome.Resolved,
        RouteId = routeId,
        RouteName = routeId,
        Message = "2 buses together",
        Location = new Point(-1.55, 53.8) { SRID = GhostBusDb.Wgs84 },
        RaisedAt = Eight.AddMinutes(minute),
        ClosedAt = Eight.AddMinutes(minute + 6),
        VehicleIds = ["a", "b"],
    };
}
