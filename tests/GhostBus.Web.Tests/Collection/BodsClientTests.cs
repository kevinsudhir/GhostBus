using System.Collections.Concurrent;
using System.Net;
using System.Text;
using GhostBus.Core.Geo;
using GhostBus.Core.Recording;
using GhostBus.Web.Collection;
using Google.Protobuf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TransitRealtime;

namespace GhostBus.Web.Tests.Collection;

public sealed class BodsClientTests
{
    private const string SecretKey = "secret-key-123";
    private static readonly CityArea Leeds = new(53.73, -1.72, 53.90, -1.40);
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 8, 0, 20, TimeSpan.Zero);
    private static readonly DateTimeOffset Reported = new(2026, 12, 9, 8, 0, 5, TimeSpan.Zero);

    [Fact]
    public async Task Reads_positions_from_a_feed_message()
    {
        var result = await GetAsync(Feed(Entity("bus1", vehicle =>
        {
            vehicle.Position.Bearing = 270;
            vehicle.Trip = new TripDescriptor { TripId = "trip1", StartDate = "20261209" };
        })));

        Assert.Equal(FeedProblem.None, result.Problem);
        Assert.Equal((Now, true), (result.Snapshot.TakenAt, result.Snapshot.Succeeded));
        var position = Assert.Single(result.Snapshot.Positions);
        Assert.Equal(("bus1", 270, Reported, "trip1", new DateOnly(2026, 12, 9)),
            (position.VehicleId, position.Bearing, position.RecordedAt, position.TripId, position.ServiceDate));
        Assert.Equal(53.8, position.Point.Lat, tolerance: 0.00001);
        Assert.Equal(-1.55, position.Point.Lon, tolerance: 0.00001);
    }

    [Fact]
    public async Task Missing_details_are_null_instead_of_blank()
    {
        var result = await GetAsync(Feed(Entity("bus1", vehicle => vehicle.Trip = new TripDescriptor { TripId = "" })));

        var position = Assert.Single(result.Snapshot.Positions);
        Assert.Null(position.Bearing);
        Assert.Null(position.TripId);
        Assert.Null(position.ServiceDate);
    }

    [Fact]
    public async Task Entries_that_cannot_be_placed_on_the_map_are_left_out()
    {
        var result = await GetAsync(Feed(
            Entity("no-position", vehicle => vehicle.Position = null),
            Entity("no-time", vehicle => vehicle.ClearTimestamp()),
            Entity("impossible-time", vehicle => vehicle.Timestamp = ulong.MaxValue / 4),
            Entity("year-50000", vehicle => vehicle.Timestamp = 1_797_984_335_000),
            Entity("good", _ => { })));

        Assert.Equal(["good"], result.Snapshot.Positions.Select(position => position.VehicleId));
    }

    [Fact]
    public async Task Timetable_download_that_stalls_is_given_up()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) });
        var client = new BodsClient(new HttpClient(handler) { BaseAddress = BodsClient.BaseAddress }, SecretKey,
            new BodsLimits { TimetableDownload = TimeSpan.FromMilliseconds(100) });
        var target = Path.Combine(Path.GetTempPath(), $"stalled-{Guid.NewGuid():N}.zip");

        try
        {
            var error = await Assert.ThrowsAsync<TimeoutException>(
                () => client.DownloadTimetableAsync("yorkshire", target, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal("The timetable took too long to download.", error.Message);
            Assert.False(File.Exists(target));
        }
        finally
        {
            File.Delete($"{target}.partial");
        }
    }

    [Fact]
    public async Task Timetable_service_may_take_longer_to_answer_than_the_usual_limit_for_requests()
    {
        var http = new HttpClient(new SlowHandler(TimeSpan.FromMilliseconds(500), () => Ok("new"u8.ToArray())))
        {
            BaseAddress = BodsClient.BaseAddress,
            Timeout = TimeSpan.FromMilliseconds(50),
        };
        var target = Path.Combine(Path.GetTempPath(), $"slow-{Guid.NewGuid():N}.zip");

        try
        {
            await new BodsClient(http, SecretKey).DownloadTimetableAsync("yorkshire", target, CancellationToken.None);

            Assert.Equal("new", await File.ReadAllTextAsync(target));
        }
        finally
        {
            File.Delete(target);
        }
    }

    [Fact]
    public async Task Service_that_never_answers_is_given_up()
    {
        var http = new HttpClient(new SlowHandler(Timeout.InfiniteTimeSpan, () => Ok([]))) { BaseAddress = BodsClient.BaseAddress };
        var soon = TimeSpan.FromMilliseconds(100);
        var client = new BodsClient(http, SecretKey, new BodsLimits { Positions = soon, TimetableAnswer = soon });
        var target = Path.Combine(Path.GetTempPath(), $"silent-{Guid.NewGuid():N}.zip");
        var patience = TimeSpan.FromSeconds(10);

        await Assert.ThrowsAsync<TimeoutException>(
            () => client.DownloadTimetableAsync("yorkshire", target, CancellationToken.None)).WaitAsync(patience);
        var positions = await client.GetPositionsAsync(Leeds, Now, CancellationToken.None).WaitAsync(patience);

        Assert.Equal(FeedProblem.Unavailable, positions.Problem);
    }

    [Fact]
    public async Task Asks_for_the_city_area_with_longitude_first()
    {
        var handler = new StubHandler(_ => Ok(Feed()));

        await ClientFor(handler).GetPositionsAsync(Leeds, Now, CancellationToken.None);

        Assert.Equal("/api/v1/gtfsrtdatafeed/", handler.RequestedUri!.AbsolutePath);
        Assert.Contains("boundingBox=-1.72,53.73,-1.4,53.9", handler.RequestedUri.Query, StringComparison.Ordinal);
        Assert.Contains($"api_key={SecretKey}", handler.RequestedUri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public Task Html_with_status_200_is_a_bad_response() =>
        AssertFailsAsync(FeedProblem.BadResponse, _ => Ok("<!DOCTYPE html><html><body>Maintenance</body></html>"u8.ToArray()));

    [Fact]
    public Task Empty_body_is_a_bad_response() => AssertFailsAsync(FeedProblem.BadResponse, _ => Ok([]));

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public Task Status_401_or_403_means_key_rejected(HttpStatusCode status) =>
        AssertFailsAsync(FeedProblem.KeyRejected, _ => new HttpResponseMessage(status));

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public Task Other_error_statuses_mean_unavailable(HttpStatusCode status) =>
        AssertFailsAsync(FeedProblem.Unavailable, _ => new HttpResponseMessage(status));

    [Fact]
    public Task Timeout_means_unavailable() =>
        AssertFailsAsync(FeedProblem.Unavailable, _ => throw new TaskCanceledException("Timed out"));

    [Fact]
    public Task Lost_connection_means_unavailable() =>
        AssertFailsAsync(FeedProblem.Unavailable, _ => throw new HttpRequestException("No connection"));

    [Fact]
    public async Task Stopping_the_application_is_not_reported_as_a_feed_problem()
    {
        var client = ClientFor(new StubHandler(_ => Ok(Feed())));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetPositionsAsync(Leeds, Now, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task Key_never_appears_in_logs()
    {
        var logs = new ConcurrentQueue<string>();
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(new ListLoggerProvider(logs)));
        services.AddHttpClient("bods", http => http.BaseAddress = BodsClient.BaseAddress)
            .ConfigurePrimaryHttpMessageHandler(() => new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)));
        await using var provider = services.BuildServiceProvider();
        var client = new BodsClient(provider.GetRequiredService<IHttpClientFactory>().CreateClient("bods"), SecretKey);

        await client.GetPositionsAsync(Leeds, Now, CancellationToken.None);

        Assert.NotEmpty(logs);
        Assert.All(logs, line => Assert.DoesNotContain(SecretKey, line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Timetable_download_replaces_the_file_only_when_complete()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllTextAsync(path, "old");

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            ClientFor(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)))
                .DownloadTimetableAsync("yorkshire", path, CancellationToken.None));
        Assert.Equal("old", await File.ReadAllTextAsync(path));

        var handler = new StubHandler(_ => Ok("new"u8.ToArray()));
        await ClientFor(handler).DownloadTimetableAsync("yorkshire", path, CancellationToken.None);
        Assert.Equal("new", await File.ReadAllTextAsync(path));
        Assert.Equal("/timetable/download/gtfs-file/yorkshire/", handler.RequestedUri!.PathAndQuery);

        File.Delete(path);
    }

    private static async Task AssertFailsAsync(FeedProblem expected, Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var result = await ClientFor(new StubHandler(respond)).GetPositionsAsync(Leeds, Now, CancellationToken.None);

        Assert.Equal(expected, result.Problem);
        Assert.Equal((Now, false), (result.Snapshot.TakenAt, result.Snapshot.Succeeded));
        Assert.Empty(result.Snapshot.Positions);
    }

    private static Task<FeedResult> GetAsync(byte[] body) =>
        ClientFor(new StubHandler(_ => Ok(body))).GetPositionsAsync(Leeds, Now, CancellationToken.None);

    private static BodsClient ClientFor(StubHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = BodsClient.BaseAddress }, SecretKey);

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    private static byte[] Feed(params FeedEntity[] entities) => new FeedMessage
    {
        Header = new FeedHeader { GtfsRealtimeVersion = "2.0" },
        Entity = { entities },
    }.ToByteArray();

    private static FeedEntity Entity(string vehicleId, Action<VehiclePosition> change)
    {
        var vehicle = new VehiclePosition
        {
            Vehicle = new VehicleDescriptor { Id = vehicleId },
            Position = new Position { Latitude = 53.8f, Longitude = -1.55f },
            Timestamp = (ulong)Reported.ToUnixTimeSeconds(),
        };
        change(vehicle);
        return new FeedEntity { Id = $"entity-{vehicleId}", Vehicle = vehicle };
    }

    private sealed class ListLoggerProvider(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            lines.Enqueue(state.ToString()!);
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Enqueue(new StringBuilder(formatter(state, exception)).Append(exception).ToString());

        public void Dispose()
        {
        }
    }

    /// <summary>A service that takes a while before it starts to answer.</summary>
    private sealed class SlowHandler(TimeSpan wait, Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(wait, cancellationToken);
            return respond();
        }
    }

    /// <summary>A connection that stays open but never sends anything.</summary>
    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken);
    }
}
