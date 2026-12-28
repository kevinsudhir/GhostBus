using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Live;

internal static class LiveEndpoints
{
    private const int NextStops = 5;
    private const int StopsListed = 20;
    private const int DeparturesListed = 10;
    private static readonly TimeSpan TrailLength = TimeSpan.FromMinutes(10);

    public static void MapLiveEndpoints(this RouteGroupBuilder api)
    {
        // Every new visitor loads hundreds of lines, and they never change, so each is read from the database once.
        api.MapGet("/lines/{id}", GetLineAsync).WithSummary("The path of a route, for drawing and for moving buses along it.")
            .CacheOutput(policy => policy.Expire(TimeSpan.FromDays(1)).SetVaryByQuery([]).SetVaryByHost(false));
        api.MapGet("/buses/{id}", GetBusAsync).WithSummary("A bus on the map now, with its next stops and recent trail.");
        api.MapGet("/stops", SearchStops).WithSummary("Bus stops with a name that matches a search.");
        api.MapGet("/stops/{id}", GetStop).WithSummary("A bus stop with the next buses to leave it, and any that seem to be missing.");
    }

    private static StopSearchDto SearchStops(string search, LiveState live)
    {
        var (total, stops) = live.SearchStops(search, StopsListed);
        return new StopSearchDto(total, [.. stops.Select(stop => stop.ToDto())]);
    }

    private static Results<Ok<StopBoardDto>, NotFound> GetStop(string id, LiveState live) =>
        live.FindDepartures(id, DeparturesListed) is var (stop, departures)
            ? TypedResults.Ok(new StopBoardDto(stop.ToDto(), [.. departures.Select(departure => departure.ToDto())]))
            : TypedResults.NotFound();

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
