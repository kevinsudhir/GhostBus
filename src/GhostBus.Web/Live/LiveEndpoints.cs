using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Live;

internal static class LiveEndpoints
{
    private const int NextStops = 5;
    private static readonly TimeSpan TrailLength = TimeSpan.FromMinutes(10);

    public static void MapLiveEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/lines/{id}", GetLineAsync).WithSummary("The path of a route, for drawing and for moving buses along it.");
        api.MapGet("/buses/{id}", GetBusAsync).WithSummary("A bus on the map now, with its next stops and recent trail.");
    }

    private static async Task<Results<Ok<LineDto>, NotFound>> GetLineAsync(
        string id, GhostBusDb db, HttpResponse response, CancellationToken ct)
    {
        // The ID is made from the path itself, so every timetable that has this ID has the same path.
        var line = await db.RouteLines.AsNoTracking().FirstOrDefaultAsync(line => line.LineId == id, ct);
        if (line is null)
        {
            return TypedResults.NotFound();
        }

        response.Headers.CacheControl = "public, max-age=86400, immutable";
        return TypedResults.Ok(line.Path.ToRouteLine().ToDto(id));
    }

    private static async Task<Results<Ok<BusDetailDto>, NotFound>> GetBusAsync(
        string id, LiveState live, GhostBusDb db, CancellationToken ct)
    {
        if (live.FindBus(id) is not var (runId, bus))
        {
            return TypedResults.NotFound();
        }

        var since = bus.RecordedAt - TrailLength;
        var trail = await db.BusPositions.AsNoTracking()
            .Where(p => p.RunId == runId && p.VehicleId == id && p.RecordedAt >= since)
            .OrderBy(p => p.RecordedAt)
            .Select(p => new { p.Location, p.RecordedAt })
            .ToListAsync(ct);

        return TypedResults.Ok(new BusDetailDto(
            bus.ToDto(), bus.Trip?.Headsign, [.. NextStopsFor(bus)], [.. trail.Select(p => new[] { p.Location.X, p.Location.Y, p.RecordedAt.ToUnixTimeSeconds() })]));
    }

    private static IEnumerable<NextStopDto> NextStopsFor(BusState bus) => bus is { Trip: { } trip, AlongMetres: { } along }
        ? trip.Stops.Where(stop => stop.AlongMetres > along).Take(NextStops).Select(ToDto)
        : [];

    private static NextStopDto ToDto(StopCall stop) => new(stop.Name, stop.Due.ToUnixTimeSeconds());
}
