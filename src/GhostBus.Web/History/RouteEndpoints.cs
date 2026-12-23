using GhostBus.Core.Detection;
using GhostBus.Web.Data;
using GhostBus.Web.Live;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.History;

internal static class RouteEndpoints
{
    private const int MostProblems = 10;

    /// <summary>With fewer updates than this, a share would say more about luck than about the route.</summary>
    private const int FewestUpdates = 20;

    public static void MapRouteEndpoints(this RouteGroupBuilder api)
    {
        var routes = api.MapGroup("/routes");
        routes.MapGet("/problems", GetProblemsAsync)
            .WithSummary("The ten routes with most possible ghosts on a day, then those least often on time. Uses the newest day by default.");
        routes.MapGet("/{routeId}/days/{date}", GetDayAsync).WithSummary("How one route did on one day.");
    }

    private static async Task<Results<Ok<ProblemRoutesDto>, NotFound>> GetProblemsAsync(
        GhostBusDb db, CancellationToken ct, DateOnly? date = null)
    {
        var days = await SummarisedRuns(db).Select(run => new { run.Id, run.ServiceDate }).ToListAsync(ct);
        DateOnly[] dates = [.. days.Select(day => day.ServiceDate).Distinct()];
        var chosen = date is null ? days.FirstOrDefault() : days.FirstOrDefault(day => day.ServiceDate == date);
        if (chosen is null)
        {
            return date is null ? TypedResults.Ok(new ProblemRoutesDto(null, dates, [])) : TypedResults.NotFound();
        }

        var summaries = await db.DailyRouteSummaries.AsNoTracking().Where(summary => summary.RunId == chosen.Id).ToListAsync(ct);
        return TypedResults.Ok(new ProblemRoutesDto(chosen.ServiceDate, dates, [.. summaries
            .Select(summary => new ProblemRouteDto(summary.RouteId, summary.RouteName, summary.Ghosts, OnTimeShare(summary)))
            .OrderByDescending(route => route.Ghosts)
            .ThenBy(route => route.OnTimeShare ?? 2) // Routes without a share come last.
            .ThenBy(route => route.Route, StringComparer.Ordinal)
            .Take(MostProblems)]));
    }

    private static async Task<Results<Ok<RouteDayDto>, NotFound>> GetDayAsync(
        string routeId, DateOnly date, GhostBusDb db, CancellationToken ct)
    {
        var run = await SummarisedRuns(db).FirstOrDefaultAsync(run => run.ServiceDate == date, ct);
        var summary = run is null ? null : await db.DailyRouteSummaries.AsNoTracking()
            .SingleOrDefaultAsync(summary => summary.RunId == run.Id && summary.RouteId == routeId, ct);
        if (run is null || summary is null)
        {
            return TypedResults.NotFound();
        }

        var ghosts = await db.TripStatuses.AsNoTracking()
            .Where(trip => trip.RunId == run.Id && trip.RouteId == routeId && trip.At >= run.VisibleFrom
                && (trip.Result == TripCheckResult.PossibleGhost || trip.Result == TripCheckResult.NoSignOfBus))
            .OrderBy(trip => trip.StartsAt)
            .ToListAsync(ct);
        var bunching = await db.Alerts.AsNoTracking()
            .Where(alert => alert.RunId == run.Id && alert.RouteId == routeId && alert.Kind == AlertKind.Bunching
                && (alert.ClosedAt == null || alert.ClosedAt > run.VisibleFrom))
            .OrderBy(alert => alert.RaisedAt)
            .ToListAsync(ct);

        return TypedResults.Ok(new RouteDayDto(
            routeId, summary.RouteName, date, OnTimeShare(summary), summary.UnclearTrips,
            [.. QuartersOf(summary)],
            [.. ghosts.Select(trip => new GhostTripDto(trip.StartsAt.ToUnixTimeSeconds(), trip.Result.ToName()))],
            [.. bunching.Select(alert => new BunchDto(alert.RaisedAt.ToUnixTimeSeconds(), alert.ClosedAt?.ToUnixTimeSeconds()))]));
    }

    /// <summary>Newest first. If a day has two runs, the later one comes first and is the one used.</summary>
    private static IQueryable<RunEntity> SummarisedRuns(GhostBusDb db) => db.Runs.AsNoTracking()
        .Where(run => db.DailyRouteSummaries.Any(summary => summary.RunId == run.Id))
        .OrderByDescending(run => run.ServiceDate).ThenByDescending(run => run.StartedAt);

    private static double? OnTimeShare(DailyRouteSummaryEntity summary) =>
        summary.Updates < FewestUpdates ? null : (double)summary.OnTimeUpdates / summary.Updates;

    private static IEnumerable<DelayQuarterDto> QuartersOf(DailyRouteSummaryEntity summary) =>
        summary.FirstQuarter is { } first
            ? summary.MedianDelays.Select((median, index) =>
                new DelayQuarterDto((first + (index * DailySummaryBuilder.Quarter)).ToUnixTimeSeconds(), median))
            : [];
}
