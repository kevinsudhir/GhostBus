using GhostBus.Core.Geo;
using GhostBus.Core.Stops;
using GhostBus.Core.Timetables;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Stops;

public sealed class StopDirectoryTests
{
    private static readonly CityArea Leeds = new(53.73, -1.72, 53.90, -1.40);

    [Theory]
    [InlineData("corn exchange")]
    [InlineData("  CORN ex ")]
    [InlineData("exch corn")]
    public void Finds_a_stop_by_the_start_of_its_words(string text) =>
        Assert.Equal(["Corn Exchange"], NamesFor(text, "Corn Exchange", "Popcorn Lane", "Cornhill"));

    [Theory]
    [InlineData("st jamess")]
    [InlineData("St James's")]
    [InlineData("st james\u2019s")]
    public void Punctuation_does_not_matter(string text) =>
        Assert.Equal(["St. James's Hospital"], NamesFor(text, "St. James's Hospital", "St John Street"));

    [Theory]
    [InlineData("")]
    [InlineData(" - ")]
    [InlineData("zzz")]
    public void Finds_nothing_when_nothing_matches(string text)
    {
        var found = DirectoryOf(TripVia("a", "49", "Bramley", "Corn Exchange")).Search(text, 10);

        Assert.Equal((0, 0), (found.Total, found.Stops.Count));
    }

    [Fact]
    public void Names_that_begin_with_the_search_come_first_and_then_the_busiest()
    {
        var directory = DirectoryOf(
            TripVia("a", "1", "Bramley", "Old Headrow", "Headrow West", "Headrow East"),
            TripVia("b", "2", "Bramley", "Old Headrow", "Headrow East"),
            TripVia("c", "3", "Bramley", "Old Headrow"));

        Assert.Equal(["Headrow East", "Headrow West", "Old Headrow"], directory.Search("headrow", 10).Stops.Select(stop => stop.Name));
    }

    [Fact]
    public void Says_how_many_match_when_only_some_are_listed()
    {
        var found = DirectoryOf(TripVia("a", "1", "Bramley", "Mill Lane", "Mill Street", "Mill Hill")).Search("mill", 2);

        Assert.Equal((3, 2), (found.Total, found.Stops.Count));
    }

    [Fact]
    public void A_stop_lists_its_routes_in_order_and_where_most_buses_go()
    {
        var directory = DirectoryOf(
            TripVia("a", "X6", "Pudsey", "Headrow"),
            TripVia("b", "10", "Bramley", "Headrow"),
            TripVia("c", "2", "Bramley", "Headrow"),
            TripVia("d", "2", "Horsforth", "Headrow"));

        var stop = directory.Find("Headrow")!;

        Assert.Equal(["2", "10", "X6"], stop.Routes);
        Assert.Equal("Bramley", stop.Towards);
    }

    [Fact]
    public void The_last_stop_of_a_trip_is_not_a_place_to_get_on()
    {
        var directory = DirectoryOf(TripVia("a", "49", "Bramley", "Headrow"));

        Assert.Null(directory.Find("Last stop"));
        Assert.Empty(directory.Search("last", 10).Stops);
    }

    [Fact]
    public void Stops_outside_the_city_are_left_out()
    {
        var trip = TripVia("a", "49", "Bramley", "Headrow", "Far Away");
        var moved = trip with { Stops = [trip.Stops[0], trip.Stops[1] with { Location = new GeoPoint(54.5, -1.55) }, trip.Stops[2]] };

        Assert.Null(DirectoryOf(moved).Find("Far Away"));
    }

    private static IEnumerable<string> NamesFor(string text, params string[] stops) =>
        DirectoryOf(TripVia("a", "49", "Bramley", stops)).Search(text, 10).Stops.Select(stop => stop.Name);

    private static StopDirectory DirectoryOf(params TripPlan[] trips) => new(new InMemoryTimetable(trips), Leeds);

    /// <summary>A trip that calls at the named stops, and then at one more where it ends.</summary>
    private static TripPlan TripVia(string tripId, string route, string headsign, params string[] stops)
    {
        string[] names = [.. stops, "Last stop"];
        var trip = Trip(tripId, "2026-12-23", [.. names.Select((_, i) => ($"08:{i:00}:00", i * 100.0))]);
        return trip with
        {
            RouteName = route,
            Headsign = headsign,
            Stops = [.. trip.Stops.Zip(names, (call, name) => call with { StopId = name, Name = name })],
        };
    }
}
