using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Timetables;

/// <summary>Imports a new timetable every night, and at start-up when there is none for today.</summary>
public sealed partial class TimetableUpdateService(
    IServiceScopeFactory scopes,
    BodsClient bods,
    CityOptions city,
    TrackingOptions tracking,
    TimeProvider time,
    ILogger<TimetableUpdateService> logger) : BackgroundService
{
    private const double LongestRetryMinutes = 60;
    private static readonly TimeZoneInfo UkTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    /// <summary>Half past three is after the last night buses and the clock changes, and before the first morning ones.</summary>
    public static DateTimeOffset NextUpdateAfter(DateTimeOffset now)
    {
        var today = UkDate(now);
        var update = At(today);
        return update > now ? update : At(today.AddDays(1));

        static DateTimeOffset At(DateOnly date)
        {
            var local = date.ToDateTime(new TimeOnly(3, 30));
            return new DateTimeOffset(local, UkTime.GetUtcOffset(local)).ToUniversalTime();
        }
    }

    public async Task<bool> IsNeededAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var today = UkDate(time.GetUtcNow());
        return !await scope.ServiceProvider.GetRequiredService<GhostBusDb>().TimetableVersions
            .AnyAsync(version => version.IsActive && version.ToDate >= today, ct);
    }

    /// <summary>Returns false if the update failed. The previous timetable then stays in use.</summary>
    public async Task<bool> TryUpdateAsync(CancellationToken ct)
    {
        var zip = Path.Combine(Path.GetTempPath(), $"timetable-{Guid.NewGuid():N}.zip");
        try
        {
            // The extra day ahead keeps the city running if tomorrow night's update fails.
            var today = UkDate(time.GetUtcNow());
            await bods.DownloadTimetableAsync(city.TimetableRegion, zip, ct);
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<TimetableStore>()
                .ImportAsync(zip, tracking.Area, today.AddDays(-1), today.AddDays(2), ct);
            LogUpdated(city.TimetableRegion);
            return true;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            LogFailed(error, city.TimetableRegion);
            return false;
        }
        finally
        {
            File.Delete(zip);
            File.Delete($"{zip}.partial");
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        if (await IsNeededAsync(stoppingToken))
        {
            await UpdateAsync();
        }

        while (true)
        {
            var wait = failures == 0 ? NextUpdateAfter(time.GetUtcNow()) - time.GetUtcNow() : RetryAfter(failures);
            await Task.Delay(wait, time, stoppingToken);
            await UpdateAsync();
        }

        async Task UpdateAsync() => failures = await TryUpdateAsync(stoppingToken) ? 0 : failures + 1;
    }

    /// <summary>
    /// A new visitor has an empty map until the first timetable arrives, so the first retries come quickly.
    /// Later ones are further apart, to be fair to a public service that is having trouble.
    /// </summary>
    private static TimeSpan RetryAfter(int failures) =>
        TimeSpan.FromMinutes(Math.Min(LongestRetryMinutes, Math.Pow(2, failures - 1)));

    private static DateOnly UkDate(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, UkTime).DateTime);

    [LoggerMessage(LogLevel.Information, "Imported a new timetable for {Region}")]
    private partial void LogUpdated(string region);

    [LoggerMessage(LogLevel.Warning, "Could not update the timetable for {Region}. The previous one stays in use")]
    private partial void LogFailed(Exception error, string region);
}
