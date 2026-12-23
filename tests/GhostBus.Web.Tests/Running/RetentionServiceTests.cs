using GhostBus.Core.Detection;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;
using GhostBus.Web.Running;
using GhostBus.Web.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;

namespace GhostBus.Web.Tests.Running;

[Collection(SharedDatabase.Name)]
public sealed class RetentionServiceTests(DatabaseFixture server)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Detailed_positions_are_deleted_after_seven_days_but_results_and_replays_stay()
    {
        var options = await server.CreateDatabaseAsync();
        Guid oldLive, recentLive, replay;
        await using (var db = new GhostBusDb(options))
        {
            var version = new TimetableVersionEntity { ImportedAt = Now, FromDate = default, ToDate = default };
            db.Add(version);
            await db.SaveChangesAsync();
            oldLive = AddRun(db, RunKind.Live, daysAgo: 8, version.Id);
            recentLive = AddRun(db, RunKind.Live, daysAgo: 6, version.Id);
            replay = AddRun(db, RunKind.Replay, daysAgo: 300, version.Id);
            await db.SaveChangesAsync();
        }

        await new RetentionService(new TestDbFactory(options), new InstantTime(Now), NullLogger<RetentionService>.Instance)
            .CleanUpAsync(CancellationToken.None);

        await using var check = new GhostBusDb(options);
        Assert.Equal(new[] { recentLive, replay }.Order(), await check.BusPositions.Select(p => p.RunId).Distinct().Order().ToListAsync());
        Assert.Equal(new[] { recentLive, replay }.Order(), await check.FeedSnapshots.Select(s => s.RunId).Distinct().Order().ToListAsync());
        Assert.Equal(3, await check.TripStatuses.CountAsync());
        Assert.Null((await check.Runs.SingleAsync(run => run.Id == oldLive)).TimetableVersionId); // So the timetable can be deleted too.
        Assert.NotNull((await check.Runs.SingleAsync(run => run.Id == replay)).TimetableVersionId);
    }

    private static Guid AddRun(GhostBusDb db, RunKind kind, int daysAgo, int versionId)
    {
        var (id, at) = (Guid.NewGuid(), Now.AddDays(-daysAgo));
        db.Add(new RunEntity
        {
            Id = id,
            Kind = kind,
            ServiceDate = DateOnly.FromDateTime(at.DateTime),
            StartedAt = at,
            VisibleFrom = at,
            CompletedAt = at,
            TimetableVersionId = versionId,
        });
        db.Add(new FeedSnapshotEntity { RunId = id, TakenAt = at, Succeeded = true });
        db.Add(new BusPositionEntity
        {
            RunId = id,
            VehicleId = "bus1",
            RecordedAt = at,
            SnapshotAt = at,
            Location = new Point(-1.55, 53.8) { SRID = GhostBusDb.Wgs84 },
            Status = BusStatus.OnTime,
        });
        db.Add(new TripStatusEntity
        {
            RunId = id,
            TripId = "t1",
            ServiceDate = default,
            RouteId = "r1",
            StartsAt = at,
            Result = TripCheckResult.Seen,
            At = at,
        });
        return id;
    }
}
