using System.Globalization;
using System.IO.Compression;
using GhostBus.Core.Geo;
using GhostBus.Core.Timetables;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Timetables;

public class GtfsReaderTests
{
    private static readonly CityArea Leeds = new(53.73, -1.72, 53.90, -1.40);
    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly DateOnly Wednesday = new(2026, 12, 23);
    private static readonly DateOnly Sunday = new(2026, 12, 27);

    [Fact]
    public void Keeps_only_trips_with_a_stop_in_the_city() =>
        Assert.Equal(["boxing", "city", "city-later", "school", "through"],
            ReadWeek().Trips.Select(trip => trip.Key.TripId).Distinct().Order());

    [Fact]
    public void Trams_and_coaches_are_left_out() => // They never appear in the bus feed, so each would look like a ghost.
        Assert.DoesNotContain(ReadWeek().Trips, trip => trip.RouteId is "tram" or "coach");

    [Fact]
    public void Reads_the_details_of_a_trip()
    {
        var trip = Single(ReadWeek(), "city", Wednesday);

        Assert.Equal(("r1", "49", "op1", 1, "North Road"),
            (trip.RouteId, trip.RouteName, trip.OperatorId, trip.Direction, trip.Headsign));
        Assert.Equal(["s1", "s2", "s3"], trip.Stops.Select(stop => stop.StopId));
        Assert.Equal("Mid Street, stop B", trip.Stops[1].Name);
        Assert.Equal(new GeoPoint(53.805, -1.55), trip.Stops[1].Location);
    }

    [Fact]
    public void Missing_names_fall_back_to_the_long_route_name_and_last_stop()
    {
        var trip = Single(ReadWeek(), "through", Wednesday);

        Assert.Equal(("Coast Link", "Far Town"), (trip.RouteName, trip.Headsign));
    }

    [Fact]
    public void First_stop_uses_departure_and_later_stops_use_arrival()
    {
        var week = ReadWeek();

        Assert.Equal(Utc("2026-12-23T08:00Z"), Single(week, "city", Wednesday).Start);
        Assert.Equal(Utc("2026-12-23T09:10Z"), Single(week, "city-later", Wednesday).End);
    }

    [Fact]
    public void StartsInCity_is_false_when_the_first_stop_is_outside()
    {
        var week = ReadWeek();

        Assert.False(Single(week, "through", Wednesday).StartsInCity);
        Assert.True(Single(week, "city", Wednesday).StartsInCity);
    }

    [Fact]
    public void Removed_calendar_date_produces_no_trip() => // Christmas Day is missing.
        Assert.Equal(["2026-12-21", "2026-12-22", "2026-12-23", "2026-12-24"], DatesOf("city"));

    [Fact]
    public void Added_calendar_date_produces_a_trip() => Assert.Equal(["2026-12-26"], DatesOf("boxing"));

    [Fact]
    public void Only_the_requested_dates_are_read()
    {
        using var zip = new GtfsZip();

        var trips = GtfsReader.Read(zip.Path, Leeds, Monday, Monday).Trips;

        Assert.Equal(4, trips.Count);
        Assert.All(trips, trip => Assert.Equal(Monday, trip.Key.ServiceDate));
    }

    [Fact]
    public void Trips_are_in_start_order()
    {
        var starts = ReadWeek().Trips.Select(trip => trip.Start).ToList();

        Assert.Equal(starts.Order(), starts);
    }

    [Fact]
    public void Drawn_line_is_put_in_sequence_order()
    {
        var trip = Single(ReadWeek(), "city", Wednesday);

        Assert.Equal([53.800, 53.805, 53.810], trip.Line.Points.Select(point => point.Lat));
        Assert.Equal(1112, trip.Stops[2].AlongMetres, tolerance: 1.0);
    }

    [Fact]
    public void Identical_lines_are_shared()
    {
        var week = ReadWeek();
        var first = Single(week, "city", Wednesday);
        var second = Single(week, "city-later", Wednesday);

        Assert.Equal(first.LineId, second.LineId);
        Assert.Same(first.Line, second.Line);
        Assert.NotEqual(first.LineId, Single(week, "through", Wednesday).LineId);
    }

    [Fact]
    public void Missing_shape_joins_the_stops()
    {
        var trip = Single(ReadWeek(), "through", Wednesday);

        Assert.Equal(trip.Stops.Select(stop => stop.Location), trip.Line.Points);
        Assert.Equal(trip.Line.CumulativeMetres, trip.Stops.Select(stop => stop.AlongMetres));
    }

    [Fact]
    public void Timetable_without_a_shapes_file_can_be_read()
    {
        using var zip = new GtfsZip(("shapes.txt", null));

        Assert.Equal(3, Single(Read(zip), "city", Wednesday).Line.Points.Count);
    }

    [Fact]
    public void Trip_with_fewer_than_two_stops_or_impossible_times_is_skipped_and_counted() =>
        Assert.Equal(2, ReadWeek().SkippedTrips); // "one-stop" and "backwards-time"

    [Theory]
    [InlineData("late", "s3")] // Unreadable time
    [InlineData("08:10:00", "unknown")] // Stop that is not listed
    [InlineData("", "s3")] // No time at the last stop
    public void Unusable_last_stop_skips_the_trip(string time, string stop)
    {
        using var zip = new GtfsZip(("stop_times.txt",
            "trip_id,arrival_time,departure_time,stop_id,stop_sequence\n" +
            $"city,08:00:00,08:00:00,s1,1\ncity,{time},{time},{stop},2\n"));

        var result = Read(zip);

        Assert.Empty(result.Trips);
        Assert.Equal(1, result.SkippedTrips);
    }

    [Fact]
    public void Stop_without_a_time_is_interpolated_by_distance() =>
        Assert.Equal(Utc("2026-12-23T08:05Z"), Single(ReadWeek(), "city", Wednesday).Stops[1].Due,
            TimeSpan.FromSeconds(1));

    [Fact]
    public void Estimated_times_are_whole_seconds()
    {
        using var zip = new GtfsZip(("stop_times.txt",
            "trip_id,arrival_time,departure_time,stop_id,stop_sequence\n" +
            "city,08:00:00,08:00:00,s1,1\ncity,,,s2,2\ncity,08:00:07,08:00:07,s3,3\n"));

        Assert.Equal(0, Single(Read(zip), "city", Wednesday).Stops[1].Due.Ticks % TimeSpan.TicksPerSecond);
    }

    [Fact]
    public void Stop_distances_never_decrease_along_a_trip()
    {
        // Out and back along one street, calling at the middle stop in both directions.
        using var zip = new GtfsZip(
            ("shapes.txt",
                "shape_id,shape_pt_lat,shape_pt_lon,shape_pt_sequence\n" +
                "line-a,53.800,-1.550,1\nline-a,53.810,-1.550,2\nline-a,53.800,-1.550,3\n"),
            ("stop_times.txt",
                "trip_id,arrival_time,departure_time,stop_id,stop_sequence\n" +
                "city,08:00:00,08:00:00,s1,1\ncity,08:05:00,08:05:00,s2,2\ncity,08:10:00,08:10:00,s3,3\n" +
                "city,08:15:00,08:15:00,s2,4\ncity,08:20:00,08:20:00,s1,5\n"));

        var distances = Single(Read(zip), "city", Wednesday).Stops.Select(stop => stop.AlongMetres).ToList();

        double[] expected = [0, 556, 1112, 1668, 2224];
        Assert.Equal(expected.Length, distances.Count);
        Assert.All(expected.Zip(distances), pair => Assert.Equal(pair.First, pair.Second, tolerance: 2.0));
    }

    [Fact]
    public void Missing_required_file_is_named_in_the_error()
    {
        using var zip = new GtfsZip(("stop_times.txt", null));

        var error = Assert.Throws<InvalidDataException>(() => Read(zip));
        Assert.Contains("stop_times.txt", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_required_column_is_named_in_the_error()
    {
        using var zip = new GtfsZip(("stops.txt", "stop_id,stop_name\ns1,City Square\n"));

        var error = Assert.Throws<InvalidDataException>(() => Read(zip));
        Assert.Contains("stop_lat", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Trimmed_file_reads_back_to_the_same_trips()
    {
        using var zip = new GtfsZip();
        var trimmed = zip.PathTo("trimmed.zip");

        GtfsReader.WriteTrimmed(zip.Path, trimmed, Leeds, Monday, Sunday);

        var (before, after) = (Read(zip), GtfsReader.Read(trimmed, Leeds, Monday, Sunday));
        Assert.Equal(before.Trips.Select(Describe), after.Trips.Select(Describe));
        Assert.Equal(before.SkippedTrips, after.SkippedTrips);
    }

    [Fact]
    public void Trimmed_file_leaves_out_everything_unrelated()
    {
        using var zip = new GtfsZip();
        var trimmed = zip.PathTo("trimmed.zip");

        GtfsReader.WriteTrimmed(zip.Path, trimmed, Leeds, Monday, Sunday);

        using var archive = ZipFile.OpenRead(trimmed);
        var text = string.Concat(archive.Entries.Select(ReadText));
        Assert.All(["outside", "out2", "X9", "op2", "unused", "tram-trip", "Blue Line"],
            unrelated => Assert.DoesNotContain(unrelated, text, StringComparison.Ordinal));
        Assert.Contains("\"Mid Street, stop B\"", text, StringComparison.Ordinal);
    }

    private static GtfsReadResult Read(GtfsZip zip) => GtfsReader.Read(zip.Path, Leeds, Monday, Sunday);

    private static GtfsReadResult ReadWeek()
    {
        using var zip = new GtfsZip();
        return Read(zip);
    }

    private static TripPlan Single(GtfsReadResult result, string tripId, DateOnly date) =>
        Assert.Single(result.Trips, trip => trip.Key == new TripKey(tripId, date));

    private static IEnumerable<string> DatesOf(string tripId) => ReadWeek().Trips
        .Where(trip => trip.Key.TripId == tripId)
        .Select(trip => trip.Key.ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    private static string Describe(TripPlan trip) => string.Join('|', (object[])
        [trip.Key, trip.RouteId, trip.JourneyKey, trip.Headsign, trip.LineId, trip.StartsInCity, .. trip.Stops]);

    private static string ReadText(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
