using System.Globalization;
using System.Net;
using GhostBus.Core.Geo;
using GhostBus.Core.Recording;
using Google.Protobuf;
using TransitRealtime;

namespace GhostBus.Web.Collection;

/// <summary>Talks to the government's Bus Open Data Service (BODS).</summary>
public sealed class BodsClient(HttpClient http, string apiKey, TimeSpan? downloadLimit = null)
{
    /// <summary>The end of the year 9999. One tracker with an impossible time must not stop the rest of the city.</summary>
    private const ulong LastTimestamp = 253_402_300_799;

    private static readonly TimeSpan UsualDownloadLimit = TimeSpan.FromMinutes(30);

    public static readonly Uri BaseAddress = new("https://data.bus-data.dft.gov.uk/");

    /// <summary>
    /// Gets the latest bus positions in an area. Feed problems are expected now and then, so they are
    /// returned as a result instead of thrown.
    /// </summary>
    public async Task<FeedResult> GetPositionsAsync(CityArea area, DateTimeOffset now, CancellationToken ct)
    {
        // The service only accepts the key in the address, so the address must never be logged or shown.
        var address = string.Create(CultureInfo.InvariantCulture,
            $"api/v1/gtfsrtdatafeed/?boundingBox={area.MinLon},{area.MinLat},{area.MaxLon},{area.MaxLat}&api_key={Uri.EscapeDataString(apiKey)}");
        try
        {
            using var response = await http.GetAsync(new Uri(address, UriKind.Relative), ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Failed(FeedProblem.KeyRejected);
            }

            if (!response.IsSuccessStatusCode)
            {
                return Failed(FeedProblem.Unavailable);
            }

            var message = FeedMessage.Parser.ParseFrom(await response.Content.ReadAsByteArrayAsync(ct));
            return message.Header is null
                ? Failed(FeedProblem.BadResponse)
                : new FeedResult(new FeedSnapshot(now, Succeeded: true, [.. ReadPositions(message)]), FeedProblem.None);
        }
        catch (InvalidProtocolBufferException)
        {
            return Failed(FeedProblem.BadResponse);
        }
        catch (Exception error) when (error is HttpRequestException or IOException
            || (error is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return Failed(FeedProblem.Unavailable);
        }

        FeedResult Failed(FeedProblem problem) => new(new FeedSnapshot(now, Succeeded: false, []), problem);
    }

    /// <summary>Downloads a region's timetable. An existing file is replaced only once the download is complete.</summary>
    public async Task DownloadTimetableAsync(string region, string targetZip, CancellationToken ct)
    {
        var address = new Uri($"timetable/download/gtfs-file/{Uri.EscapeDataString(region)}/", UriKind.Relative);
        var partial = $"{targetZip}.partial";

        // HttpClient only limits the wait for the first bytes, so a connection that stalls later needs its own limit.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(downloadLimit ?? UsualDownloadLimit);
        try
        {
            using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            response.EnsureSuccessStatusCode();
            await using var file = File.Create(partial);
            await response.Content.CopyToAsync(file, limit.Token);
        }
        catch (OperationCanceledException error) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("The timetable took too long to download.", error);
        }

        File.Move(partial, targetZip, overwrite: true);
    }

    private static IEnumerable<RawPosition> ReadPositions(FeedMessage message)
    {
        foreach (var entity in message.Entity)
        {
            if (entity.Vehicle is not { Position: { } position, HasTimestamp: true, Timestamp: <= LastTimestamp } vehicle)
            {
                continue;
            }

            yield return new RawPosition(
                vehicle.Vehicle is { HasId: true } descriptor ? descriptor.Id : entity.Id,
                new GeoPoint(position.Latitude, position.Longitude),
                position.HasBearing ? position.Bearing : null,
                DateTimeOffset.FromUnixTimeSeconds((long)vehicle.Timestamp),
                vehicle.Trip?.TripId is { Length: > 0 } tripId ? tripId : null,
                DateOnly.TryParseExact(vehicle.Trip?.StartDate, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    ? date
                    : null);
        }
    }
}
