using GhostBus.Core.Geo;
using GhostBus.Core.Tests.Timetables;
using GhostBus.Core.Timetables;
using GhostBus.Web.Data;
using GhostBus.Web.Tests.Data;
using GhostBus.Web.Timetables;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace GhostBus.Web.Tests.Timetables;

[Collection(SharedDatabase.Name)]
public sealed class TimetableStoreTests(DatabaseFixture server) : IAsyncLifetime
{
    private static readonly CityArea Leeds = new(53.73, -1.72, 53.90, -1.40);
    private static readonly DateOnly Tuesday = new(2026, 12, 22);
    private static readonly DateOnly Wednesday = new(2026, 12, 23);
    private static readonly DateOnly Thursday = new(2026, 12, 24);
    private static readonly DateTimeOffset Midnight = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);

    private readonly GtfsZip _zip = new();
    private DbContextOptions<GhostBusDb> _options = null!;

    public async Task InitializeAsync() => _options = await server.CreateDatabaseAsync();

    public Task DisposeAsync()
    {
        _zip.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Imported_trips_load_back_unchanged()
    {
        await ImportAsync(_zip);

        var loaded = await LoadAsync(Wednesday);

        var expected = GtfsReader.Read(_zip.Path, Leeds, Wednesday, Wednesday).Trips;
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Select(Describe).Order(), AllTrips(loaded!).Select(Describe).Order());
    }

    [Theory]
    [InlineData("23:50:00", "25:10:00", "2026-12-22 2026-12-23")] // Last night's service is still running after midnight.
    [InlineData("05:30:00", "06:10:00", "2026-12-23 2026-12-24")] // Tomorrow's first services start before the next reload.
    [InlineData("12:00:00", "12:40:00", "2026-12-23")]
    public async Task Only_trips_needed_around_the_day_are_loaded(string start, string end, string expectedDates)
    {
        using var zip = new GtfsZip(("stop_times.txt",
            "trip_id,arrival_time,departure_time,stop_id,stop_sequence\n" +
            $"city,{start},{start},s1,1\ncity,{end},{end},s3,2\n"));
        await ImportAsync(zip);

        var loaded = await LoadAsync(Wednesday);

        Assert.Equal(expectedDates, string.Join(' ', AllTrips(loaded!).Select(trip => $"{trip.Key.ServiceDate:yyyy-MM-dd}")));
    }

    [Fact]
    public async Task Import_finishes_even_when_the_database_is_slower_than_the_usual_limit()
    {
        await using (var db = new GhostBusDb(_options))
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE FUNCTION be_slow() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN PERFORM pg_sleep(1.5); RETURN NULL; END';
                CREATE TRIGGER slow AFTER INSERT ON "TripStops" FOR EACH STATEMENT EXECUTE FUNCTION be_slow();
                CREATE TRIGGER slow AFTER UPDATE ON "TimetableVersions" FOR EACH STATEMENT EXECUTE FUNCTION be_slow();
                """);
        }

        var connection = new NpgsqlConnectionStringBuilder(RelationalOptionsExtension.Extract(_options).ConnectionString) { CommandTimeout = 1 };
        _options = new DbContextOptionsBuilder<GhostBusDb>().UseGhostBusDatabase(connection.ConnectionString).Options;

        await ImportAsync(_zip);

        Assert.NotNull(await LoadAsync(Wednesday));
    }

    [Fact]
    public async Task Trips_on_the_same_path_share_one_line_after_loading()
    {
        await ImportAsync(_zip);

        var loaded = await LoadAsync(Wednesday);

        Assert.Same(loaded!.Timetable.Find("city", Wednesday, Midnight)!.Line,
            loaded.Timetable.Find("city-later", Wednesday, Midnight)!.Line);
    }

    [Fact]
    public async Task Nothing_is_loaded_before_the_first_import() => Assert.Null(await LoadAsync(Wednesday));

    [Fact]
    public async Task Second_import_becomes_the_active_version()
    {
        await ImportAsync(_zip);
        var first = await LoadAsync(Wednesday);
        await ImportAsync(_zip);
        var second = await LoadAsync(Wednesday);

        Assert.NotEqual(first!.VersionId, second!.VersionId);
    }

    [Fact]
    public async Task Failed_import_leaves_the_previous_version_active()
    {
        await ImportAsync(_zip);
        var before = await LoadAsync(Wednesday);
        using var corrupt = new GtfsZip(("stop_times.txt", "trip_id,arrival_time\ncity,08:00:00\n"));

        await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync(corrupt));

        Assert.Equal(before!.VersionId, (await LoadAsync(Wednesday))!.VersionId);
        Assert.Equal(1, await CountAsync(db => db.TimetableVersions));
    }

    [Fact]
    public async Task Timetable_without_any_city_trips_is_refused()
    {
        await ImportAsync(_zip);
        using var empty = new GtfsZip(("trips.txt", "route_id,service_id,trip_id\n"));

        await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync(empty));

        Assert.NotNull(await LoadAsync(Wednesday));
    }

    [Fact]
    public async Task Old_versions_are_deleted_unless_a_run_still_needs_them()
    {
        await ImportAsync(_zip);
        var usedByRun = (await LoadAsync(Wednesday))!.VersionId;
        await using (var db = new GhostBusDb(_options))
        {
            db.Runs.Add(new RunEntity
            {
                Id = Guid.NewGuid(),
                Kind = RunKind.Live,
                ServiceDate = Wednesday,
                StartedAt = Midnight,
                VisibleFrom = Midnight,
                TimetableVersionId = usedByRun,
            });
            await db.SaveChangesAsync();
        }

        await ImportAsync(_zip);
        await ImportAsync(_zip);
        var active = (await LoadAsync(Wednesday))!.VersionId;

        await using var check = new GhostBusDb(_options);
        Assert.Equal([usedByRun, active], await check.TimetableVersions.Select(version => version.Id).Order().ToListAsync());
        Assert.Equal(2, await check.Trips.CountAsync(trip => trip.TripId == "city"));
    }

    private async Task ImportAsync(GtfsZip zip)
    {
        await using var db = new GhostBusDb(_options);
        await new TimetableStore(db, TimeProvider.System).ImportAsync(zip.Path, Leeds, Tuesday, Thursday, CancellationToken.None);
    }

    private async Task<LoadedTimetable?> LoadAsync(DateOnly date)
    {
        await using var db = new GhostBusDb(_options);
        return await new TimetableStore(db, TimeProvider.System).LoadAsync(date, CancellationToken.None);
    }

    private async Task<int> CountAsync<T>(Func<GhostBusDb, IQueryable<T>> query)
    {
        await using var db = new GhostBusDb(_options);
        return await query(db).CountAsync();
    }

    private static IReadOnlyList<TripPlan> AllTrips(LoadedTimetable loaded) =>
        loaded.Timetable.StartingBetween(Midnight.AddDays(-3), Midnight.AddDays(3));

    private static string Describe(TripPlan trip) => string.Join('|', (object[])
    [
        trip.Key, trip.RouteId, trip.JourneyKey, trip.Headsign, trip.LineId, trip.StartsInCity,
        .. trip.Stops, .. trip.Line.Points,
    ]);
}
