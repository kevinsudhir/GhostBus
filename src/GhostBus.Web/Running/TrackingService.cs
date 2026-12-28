using System.Security.Cryptography;
using System.Text;
using GhostBus.Core;
using GhostBus.Core.Detection;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.Timetables;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Running;

/// <summary>Keeps the city running: live data when there is a key, otherwise the demo recording in a loop.</summary>
public sealed partial class TrackingService(
    IDbContextFactory<GhostBusDb> databases,
    RunProcessor processor,
    IUpdateSink sink,
    DemoOptions demo,
    TrackingOptions tracking,
    TimeProvider time,
    ILogger<TrackingService> logger,
    BodsClient? bods = null) : BackgroundService
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TimetablePollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeZoneInfo UkTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    /// <summary>
    /// The service day at a moment, and when it ends. Days change at four in the morning, once the new
    /// timetable is ready and the last night buses have finished.
    /// </summary>
    public static (DateOnly Date, DateTimeOffset End) LiveDayAt(DateTimeOffset now)
    {
        var fourOClock = new TimeOnly(4, 0);
        var uk = TimeZoneInfo.ConvertTime(now, UkTime).DateTime;
        var date = DateOnly.FromDateTime(uk);
        if (TimeOnly.FromDateTime(uk) < fourOClock)
        {
            date = date.AddDays(-1);
        }

        var end = date.AddDays(1).ToDateTime(fourOClock);
        return (date, new DateTimeOffset(end, UkTime.GetUtcOffset(end)).ToUniversalTime());
    }

    /// <summary>Runs until stopped.</summary>
    public Task RunAsync(CancellationToken ct) => bods is null ? RunDemoAsync(ct) : RunLiveAsync(bods, ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                await RunAsync(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                LogStopped(error, RetryAfter);
                await Task.Delay(RetryAfter, time, stoppingToken);
            }
        }
    }

    private async Task RunLiveAsync(BodsClient client, CancellationToken ct)
    {
        while (true)
        {
            var (date, end) = LiveDayAt(time.GetUtcNow());
            var run = await FindOrAddLiveRunAsync(date, ct);
            await processor.RunAsync(run, new BodsPositionSource(client, tracking.Area, end, time), sink, ct);
        }
    }

    private async Task<Guid> FindOrAddLiveRunAsync(DateOnly date, CancellationToken ct)
    {
        var hasLogged = false;
        while (true)
        {
            await using var db = await databases.CreateDbContextAsync(ct);
            var existing = await db.Runs.AsNoTracking().SingleOrDefaultAsync(r => r.Kind == RunKind.Live && r.ServiceDate == date, ct);
            if (existing is not null)
            {
                return existing.Id;
            }

            var version = await db.TimetableVersions.AsNoTracking()
                .SingleOrDefaultAsync(v => v.IsActive && v.FromDate <= date && v.ToDate >= date, ct);
            if (version is not null)
            {
                return await AddRunAsync(db, RunKind.Live, date, visibleFrom: time.GetUtcNow(), version.Id, ct);
            }

            if (!hasLogged)
            {
                LogWaitingForTimetable(date);
                hasLogged = true;
            }

            await Task.Delay(TimetablePollInterval, time, ct);
        }
    }

    private async Task RunDemoAsync(CancellationToken ct)
    {
        if (!File.Exists(demo.RecordingPath) || !File.Exists(demo.TimetablePath))
        {
            throw new InvalidOperationException(
                $"Set BODS_API_KEY for live data, or provide a demo recording at {demo.RecordingPath} and its timetable at {demo.TimetablePath}.");
        }

        var first = await RecordingFile.ReadAsync(demo.RecordingPath, ct).FirstAsync(ct);
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(first.TakenAt, UkTime).DateTime);
        var visibleFrom = first.TakenAt + demo.WarmUp;
        var versionId = await PrepareReplayAsync(date, visibleFrom, ct);
        while (true)
        {
            await using var db = await databases.CreateDbContextAsync(ct);
            db.AllowBackgroundWork();
            await db.Runs.Where(run => run.Kind == RunKind.DemoLoop).ExecuteDeleteAsync(ct);
            var run = await AddRunAsync(db, RunKind.DemoLoop, date, visibleFrom, versionId, ct);
            await processor.RunAsync(run, PlayRecording(speed: 1), sink, ct);
            await sink.EndRecordingAsync(ct); // The next start takes up to a minute, and the buses stand still until then.
        }
    }

    /// <summary>Processes the whole recording once at full speed, so visitors can replay it straight away.</summary>
    /// <returns>The ID of the recording's timetable.</returns>
    private async Task<int> PrepareReplayAsync(DateOnly date, DateTimeOffset visibleFrom, CancellationToken ct)
    {
        await using var db = await databases.CreateDbContextAsync(ct);
        db.AllowBackgroundWork();
        var fingerprint = await FingerprintAsync(ct);
        var ready = await db.Runs.AsNoTracking()
            .FirstOrDefaultAsync(run => run.Kind == RunKind.Replay && run.Fingerprint == fingerprint && run.CompletedAt != null, ct);
        if (ready is { TimetableVersionId: { } readyVersion })
        {
            return readyVersion;
        }

        LogPreparingReplay(date);
        await db.Runs.Where(run => run.Kind != RunKind.Live).ExecuteDeleteAsync(ct);
        var store = new TimetableStore(db, time);
        await store.ImportAsync(demo.TimetablePath, tracking.Area, date.AddDays(-1), date.AddDays(1), ct);
        var versionId = await db.TimetableVersions.Where(version => version.IsActive).Select(version => version.Id).SingleAsync(ct);
        var run = await AddRunAsync(db, RunKind.Replay, date, visibleFrom, versionId, ct, fingerprint);
        await processor.RunAsync(run, PlayRecording(speed: null), new HiddenSink(), ct);
        return versionId;
    }

    /// <summary>Changes with the rules, their limits and the demo files, so a stored replay never shows old results.</summary>
    private async Task<string> FingerprintAsync(CancellationToken ct)
    {
        await using var recording = File.OpenRead(demo.RecordingPath);
        await using var timetable = File.OpenRead(demo.TimetablePath);
        var parts = string.Join('|',
            typeof(CityTracker).Assembly.ManifestModule.ModuleVersionId, tracking, demo.WarmUp,
            Convert.ToHexString(await SHA256.HashDataAsync(recording, ct)),
            Convert.ToHexString(await SHA256.HashDataAsync(timetable, ct)));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(parts)));
    }

    private RecordingPositionSource PlayRecording(double? speed) => new(demo.RecordingPath, speed, demo.WarmUp, time);

    private async Task<Guid> AddRunAsync(
        GhostBusDb db, RunKind kind, DateOnly date, DateTimeOffset visibleFrom, int versionId, CancellationToken ct, string? fingerprint = null)
    {
        var run = new RunEntity
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            ServiceDate = date,
            StartedAt = time.GetUtcNow(),
            VisibleFrom = visibleFrom,
            TimetableVersionId = versionId,
            Fingerprint = fingerprint,
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync(ct);
        return run.Id;
    }

    [LoggerMessage(LogLevel.Information, "Waiting for a timetable that covers {Date}")]
    private partial void LogWaitingForTimetable(DateOnly date);

    [LoggerMessage(LogLevel.Information, "Preparing the replay for {Date}")]
    private partial void LogPreparingReplay(DateOnly date);

    [LoggerMessage(LogLevel.Error, "Tracking stopped. Trying again in {RetryAfter}")]
    private partial void LogStopped(Exception error, TimeSpan retryAfter);

    private sealed class HiddenSink : IUpdateSink
    {
        public Task BeginAsync(
            RunEntity run,
            ITimetable timetable,
            IReadOnlyCollection<BusState> buses,
            IReadOnlyCollection<BusState> recent,
            IReadOnlyCollection<Alert> openAlerts,
            CancellationToken ct) => Task.CompletedTask;

        public Task PublishAsync(CityUpdate update, FeedProblem problem, CancellationToken ct) => Task.CompletedTask;

        public Task EndRecordingAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
