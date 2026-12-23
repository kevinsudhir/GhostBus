using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Data;

public sealed class GhostBusDb(DbContextOptions<GhostBusDb> options) : DbContext(options)
{
    /// <summary>The usual reference for GPS coordinates.</summary>
    public const int Wgs84 = 4326;

    public DbSet<TimetableVersionEntity> TimetableVersions => Set<TimetableVersionEntity>();

    public DbSet<RouteEntity> Routes => Set<RouteEntity>();

    public DbSet<RouteLineEntity> RouteLines => Set<RouteLineEntity>();

    public DbSet<StopEntity> Stops => Set<StopEntity>();

    public DbSet<TripEntity> Trips => Set<TripEntity>();

    public DbSet<TripStopEntity> TripStops => Set<TripStopEntity>();

    public DbSet<RunEntity> Runs => Set<RunEntity>();

    public DbSet<FeedSnapshotEntity> FeedSnapshots => Set<FeedSnapshotEntity>();

    public DbSet<BusPositionEntity> BusPositions => Set<BusPositionEntity>();

    public DbSet<TripStatusEntity> TripStatuses => Set<TripStatusEntity>();

    public DbSet<AlertEntity> Alerts => Set<AlertEntity>();

    public DbSet<DailyRouteSummaryEntity> DailyRouteSummaries => Set<DailyRouteSummaryEntity>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<Enum>().HaveConversion<string>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("postgis");

        modelBuilder.Entity<TimetableVersionEntity>()
            .HasIndex(version => version.IsActive).IsUnique().HasFilter("\"IsActive\"");

        modelBuilder.Entity<RouteEntity>(route =>
        {
            route.HasKey(r => new { r.VersionId, r.RouteId });
            route.HasOne<TimetableVersionEntity>().WithMany().HasForeignKey(r => r.VersionId);
        });
        modelBuilder.Entity<RouteLineEntity>(line =>
        {
            line.HasKey(l => new { l.VersionId, l.LineId });
            line.Property(l => l.Path).HasColumnType($"geometry(LineString, {Wgs84})");
            line.HasOne<TimetableVersionEntity>().WithMany().HasForeignKey(l => l.VersionId);
        });
        modelBuilder.Entity<StopEntity>(stop =>
        {
            stop.HasKey(s => new { s.VersionId, s.StopId });
            stop.Property(s => s.Location).HasColumnType($"geometry(Point, {Wgs84})");
            stop.HasOne<TimetableVersionEntity>().WithMany().HasForeignKey(s => s.VersionId);
        });
        modelBuilder.Entity<TripEntity>(trip =>
        {
            trip.HasKey(t => new { t.VersionId, t.TripId });
            trip.HasOne<TimetableVersionEntity>().WithMany().HasForeignKey(t => t.VersionId);
        });
        modelBuilder.Entity<TripStopEntity>(stop =>
        {
            stop.HasKey(s => new { s.VersionId, s.TripId, s.Position });
            stop.HasOne<TripEntity>().WithMany().HasForeignKey(s => new { s.VersionId, s.TripId });
        });

        // A run keeps its timetable, because replays need the routes and stops of that day.
        modelBuilder.Entity<RunEntity>()
            .HasOne<TimetableVersionEntity>().WithMany().HasForeignKey(run => run.TimetableVersionId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FeedSnapshotEntity>(snapshot =>
        {
            snapshot.HasKey(s => new { s.RunId, s.TakenAt });
            snapshot.HasOne<RunEntity>().WithMany().HasForeignKey(s => s.RunId);
        });
        modelBuilder.Entity<BusPositionEntity>(position =>
        {
            position.HasKey(p => new { p.RunId, p.VehicleId, p.RecordedAt });
            position.HasIndex(p => new { p.RunId, p.RecordedAt });
            position.Property(p => p.Location).HasColumnType($"geometry(Point, {Wgs84})");
            position.HasOne<RunEntity>().WithMany().HasForeignKey(p => p.RunId);
        });
        modelBuilder.Entity<TripStatusEntity>(status =>
        {
            status.HasKey(s => new { s.RunId, s.TripId, s.ServiceDate });
            status.HasOne<RunEntity>().WithMany().HasForeignKey(s => s.RunId);
        });
        modelBuilder.Entity<AlertEntity>(alert =>
        {
            alert.HasKey(a => new { a.RunId, a.AlertId });
            alert.Property(a => a.Location).HasColumnType($"geometry(Point, {Wgs84})");
            alert.HasOne<RunEntity>().WithMany().HasForeignKey(a => a.RunId);
        });
        modelBuilder.Entity<DailyRouteSummaryEntity>(summary =>
        {
            summary.HasKey(s => new { s.RunId, s.RouteId });
            summary.HasOne<RunEntity>().WithMany().HasForeignKey(s => s.RunId);
        });
    }
}

public static class GhostBusDbSetup
{
    /// <summary>
    /// For background work on whole days of data. The usual 30 seconds protects visitors from waiting, but
    /// on a busy or slow computer it would stop an import that was nearly done.
    /// </summary>
    public static readonly TimeSpan BackgroundTimeout = TimeSpan.FromMinutes(10);

    public static void AllowBackgroundWork(this GhostBusDb db) => db.Database.SetCommandTimeout(BackgroundTimeout);

    public static TBuilder UseGhostBusDatabase<TBuilder>(this TBuilder builder, string connectionString)
        where TBuilder : DbContextOptionsBuilder
    {
        builder.UseNpgsql(connectionString, postgres => postgres.UseNetTopologySuite());
        return builder;
    }
}
