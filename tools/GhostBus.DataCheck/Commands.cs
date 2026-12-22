using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.Web.Collection;

namespace GhostBus.DataCheck;

internal static class Commands
{
    private const string Usage = """
        record --cities leeds,manchester --minutes 30 --out <folder>
        timetable --city leeds --out <zip>
        trim --city leeds --gtfs <zip> --date 2026-12-22 --out <zip>
        check --city leeds --recording <file> --gtfs <zip>
        """;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);

    public static async Task<int> RunAsync(string[] args)
    {
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, press) =>
        {
            press.Cancel = true;
            stop.Cancel();
        };

        var options = args.Skip(1).Chunk(2).Where(pair => pair.Length == 2).ToDictionary(pair => pair[0].TrimStart('-'), pair => pair[1]);
        try
        {
            switch (args.FirstOrDefault())
            {
                case "record":
                    await RecordAsync(options["cities"].Split(','), Number(options["minutes"]), options["out"], stop.Token);
                    return 0;
                case "timetable":
                    await CreateClient().DownloadTimetableAsync(CandidateCity.Find(options["city"]).Region, options["out"], stop.Token);
                    return 0;
                case "trim":
                    var date = DateOnly.Parse(options["date"], CultureInfo.InvariantCulture);
                    GtfsReader.WriteTrimmed(options["gtfs"], options["out"], CandidateCity.Find(options["city"]).Area, date.AddDays(-1), date);
                    return 0;
                case "check":
                    await CheckAsync(CandidateCity.Find(options["city"]), options["recording"], options["gtfs"], stop.Token);
                    return 0;
                default:
                    await Console.Error.WriteLineAsync(Usage);
                    return 1;
            }
        }
        catch (KeyNotFoundException)
        {
            await Console.Error.WriteLineAsync(Usage);
            return 1;
        }
    }

    private static async Task RecordAsync(string[] cityNames, int minutes, string folder, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        var client = CreateClient();
        var end = DateTimeOffset.UtcNow.AddMinutes(minutes);
        await Task.WhenAll(cityNames.Select(CandidateCity.Find).Select(city =>
            RecordingFile.WriteAsync(Path.Combine(folder, $"{city.Name}.recording.jsonl.gz"), Collect(client, city, end, ct), ct)));
    }

    private static async IAsyncEnumerable<FeedSnapshot> Collect(
        BodsClient client, CandidateCity city, DateTimeOffset end, [EnumeratorCancellation] CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            var result = await client.GetPositionsAsync(city.Area, DateTimeOffset.UtcNow, ct);
            Console.WriteLine($"{DateTimeOffset.UtcNow:HH:mm:ss} {city.Name}: {result.Problem}, {result.Snapshot.Positions.Count} buses");
            if (result.Problem == FeedProblem.KeyRejected)
            {
                throw new InvalidOperationException("The bus data key was not accepted. Check BODS_API_KEY.");
            }

            yield return result.Snapshot;
        }
        while (DateTimeOffset.UtcNow < end && await timer.WaitForNextTickAsync(ct));
    }

    private static async Task CheckAsync(CandidateCity city, string recording, string gtfs, CancellationToken ct)
    {
        var snapshots = await RecordingFile.ReadAsync(recording, ct).ToListAsync(ct);
        var date = ServiceDateOf(snapshots[0].TakenAt);
        var stopwatch = Stopwatch.StartNew();
        var timetable = GtfsReader.Read(gtfs, city.Area, date.AddDays(-1), date);
        var readSeconds = stopwatch.Elapsed.TotalSeconds;
        var quality = DataQuality.Measure(snapshots, new InMemoryTimetable(timetable.Trips));

        // Lines made by joining stops have exactly one point per stop.
        var drawn = timetable.Trips.Count(trip => trip.Line.Points.Count != trip.Stops.Count);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"""
            {city.Name}
              Recording              {snapshots.Count} snapshots, {snapshots.Count(snapshot => !snapshot.Succeeded)} failed, {snapshots.Average(snapshot => snapshot.Positions.Count):F0} buses on average
              Moving buses           {quality.MovingBuses}
              Matched to timetable   {quality.MatchedShare:P1}
              No trip ID             {quality.MissingTripIdShare:P1}
              Trip ID not found      {quality.UnknownTripIdShare:P1}
              Between positions      {quality.MedianSecondsBetweenPositions:F0} s (median)
              Shared vehicle IDs     {quality.SharedIdShare:P1}
              Due trips with a bus   {quality.SeenTripShare:P1} of {quality.DueTrips}
              Timetable              {timetable.Trips.Count} trips, {timetable.SkippedTrips} skipped, {(double)drawn / timetable.Trips.Count:P1} with a drawn line, read in {readSeconds:F0} s
              Operators (due, seen)  {string.Join(", ", quality.Operators.Take(8).Select(op => $"{op.OperatorId} {op.DueTrips}/{op.SeenTrips}"))}
            """));
    }

    private static DateOnly ServiceDateOf(DateTimeOffset time) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(time, "Europe/London").DateTime);

    private static BodsClient CreateClient()
    {
        // A variable added in Windows settings is not visible to programs that were already open.
        var key = Environment.GetEnvironmentVariable("BODS_API_KEY")
            ?? Environment.GetEnvironmentVariable("BODS_API_KEY", EnvironmentVariableTarget.User)
            ?? throw new InvalidOperationException("Set the BODS_API_KEY environment variable first.");

        return new BodsClient(new HttpClient { BaseAddress = BodsClient.BaseAddress }, key);
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
}
