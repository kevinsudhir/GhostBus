using System.Globalization;
using System.Net;
using GhostBus.Core.Tests.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.Tests.Collection;
using GhostBus.Web.Tests.Data;
using GhostBus.Web.Timetables;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GhostBus.Web.Tests.Timetables;

[Collection(SharedDatabase.Name)]
public sealed class TimetableUpdateServiceTests(DatabaseFixture server)
{
    private static readonly DateTimeOffset Wednesday = Utc("2026-12-23T10:00Z");

    [Theory]
    [InlineData("2026-12-09T02:00Z", "2026-12-09T03:30Z")]
    [InlineData("2026-12-09T03:30Z", "2026-12-10T03:30Z")]
    [InlineData("2026-06-10T12:00Z", "2026-06-11T02:30Z")] // Summer time
    [InlineData("2026-03-28T12:00Z", "2026-03-29T02:30Z")] // The night the clocks go forward
    [InlineData("2026-10-24T12:00Z", "2026-10-25T03:30Z")] // The night the clocks go back
    public void Next_update_is_at_half_past_three_uk_time(string now, string expected) =>
        Assert.Equal(Utc(expected), TimetableUpdateService.NextUpdateAfter(Utc(now)));

    [Fact]
    public async Task Update_downloads_the_city_timetable_from_yesterday_to_two_days_ahead()
    {
        using var zip = new GtfsZip();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(File.ReadAllBytes(zip.Path)),
        });
        await using var services = await CreateServicesAsync();
        var updates = CreateUpdates(services, handler);
        Assert.True(await updates.IsNeededAsync(CancellationToken.None));

        Assert.True(await updates.TryUpdateAsync(CancellationToken.None));

        Assert.EndsWith("/yorkshire/", handler.RequestedUri!.AbsolutePath, StringComparison.Ordinal);
        var version = await ActiveVersionAsync(services);
        Assert.Equal((new DateOnly(2026, 12, 22), new DateOnly(2026, 12, 25)), (version!.FromDate, version.ToDate));
        Assert.False(await updates.IsNeededAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Failed_download_is_reported_and_not_thrown()
    {
        await using var services = await CreateServicesAsync();
        var updates = CreateUpdates(services, new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)));

        Assert.False(await updates.TryUpdateAsync(CancellationToken.None));

        Assert.Null(await ActiveVersionAsync(services));
    }

    [Fact]
    public async Task Failed_download_is_tried_again_soon_and_then_less_and_less_often()
    {
        const int Attempts = 9;
        var time = new InstantTime(Wednesday);
        await using var services = await CreateServicesAsync(time);
        var (attempts, enough) = (0, new TaskCompletionSource());
        using var updates = CreateUpdates(services, new StubHandler(_ =>
        {
            if (Interlocked.Increment(ref attempts) == Attempts)
            {
                enough.SetResult();
            }

            return new HttpResponseMessage(HttpStatusCode.BadGateway);
        }));

        await updates.StartAsync(CancellationToken.None);
        await enough.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await updates.StopAsync(CancellationToken.None);

        Assert.Equal([1, 2, 4, 8, 16, 32, 60, 60], time.Waits.Take(Attempts - 1).Select(wait => wait.TotalMinutes));
    }

    [Fact]
    public async Task Timetable_that_no_longer_covers_today_needs_an_update()
    {
        await using var services = await CreateServicesAsync();
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GhostBusDb>();
            db.Add(new TimetableVersionEntity
            {
                ImportedAt = Wednesday.AddDays(-5),
                FromDate = new DateOnly(2026, 12, 18),
                ToDate = new DateOnly(2026, 12, 22),
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        Assert.True(await CreateUpdates(services, new StubHandler(_ => new HttpResponseMessage())).IsNeededAsync(CancellationToken.None));
    }

    private async Task<ServiceProvider> CreateServicesAsync(TimeProvider? time = null)
    {
        var options = await server.CreateDatabaseAsync();
        return new ServiceCollection()
            .AddScoped(_ => new GhostBusDb(options))
            .AddSingleton(time ?? new FixedTime(Wednesday))
            .AddScoped<TimetableStore>()
            .BuildServiceProvider();
    }

    private static TimetableUpdateService CreateUpdates(ServiceProvider services, StubHandler handler) => new(
        services.GetRequiredService<IServiceScopeFactory>(),
        new BodsClient(new HttpClient(handler) { BaseAddress = BodsClient.BaseAddress }, "key"),
        new CityOptions(),
        new TrackingOptions(),
        services.GetRequiredService<TimeProvider>(),
        NullLogger<TimetableUpdateService>.Instance);

    private static async Task<TimetableVersionEntity?> ActiveVersionAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GhostBusDb>().TimetableVersions.SingleOrDefaultAsync(v => v.IsActive);
    }

    private static DateTimeOffset Utc(string time) =>
        DateTimeOffset.Parse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
