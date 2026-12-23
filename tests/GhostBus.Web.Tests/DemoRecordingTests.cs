using System.Text.Json;
using GhostBus.Core;
using GhostBus.Core.Detection;
using GhostBus.Core.Recording;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Web.Tests;

/// <summary>
/// Runs the whole demo through the rules. Ten alerts of each new recording are checked by hand against its
/// positions before the expected list is saved, so a change here means the rules have changed.
/// </summary>
public sealed class DemoRecordingTests
{
    /// <summary>Set this to save a new list, after making a new recording or changing a rule on purpose.</summary>
    private const string SaveVariable = "SAVE_EXPECTED_ALERTS";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };

    [Fact]
    public async Task Demo_recording_gives_the_checked_alerts()
    {
        var alerts = await FindAlertsAsync();

        var file = DemoFile("expected-alerts.json");
        if (Environment.GetEnvironmentVariable(SaveVariable) is not null)
        {
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(alerts, Json) + "\n");
        }

        Assert.Equal(JsonSerializer.Deserialize<List<ExpectedAlert>>(await File.ReadAllTextAsync(file), Json), alerts);
    }

    private static async Task<List<ExpectedAlert>> FindAlertsAsync()
    {
        CityTracker? tracker = null;
        var alerts = new Dictionary<string, Alert>();
        await foreach (var snapshot in RecordingFile.ReadAsync(DemoFile("positions.jsonl.gz")))
        {
            tracker ??= new CityTracker(ReadTimetable(DateOnly.FromDateTime(snapshot.TakenAt.UtcDateTime)), new TrackingOptions());
            foreach (var alert in tracker.Process(snapshot).Alerts)
            {
                alerts[alert.Id] = alert;
            }
        }

        return [.. alerts.Values.OrderBy(alert => alert.Id, StringComparer.Ordinal).Select(alert =>
            new ExpectedAlert(alert.Id, alert.RouteName, alert.Outcome.ToString(), alert.RaisedAt, alert.ClosedAt))];
    }

    private static InMemoryTimetable ReadTimetable(DateOnly date) =>
        new(GtfsReader.Read(DemoFile("timetable.zip"), new TrackingOptions().Area, date.AddDays(-1), date.AddDays(1)).Trips);

    private static string DemoFile(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "GhostBus.slnx")))
        {
            folder = folder.Parent ?? throw new InvalidOperationException("The repository folder was not found.");
        }

        return Path.Combine(folder.FullName, "data", "demo", name);
    }

    private sealed record ExpectedAlert(string Id, string Route, string Outcome, DateTimeOffset RaisedAt, DateTimeOffset? ClosedAt);
}
