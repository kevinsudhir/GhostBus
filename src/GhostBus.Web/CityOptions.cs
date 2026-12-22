namespace GhostBus.Web;

public sealed record CityOptions
{
    public string Name { get; init; } = "Leeds";

    /// <summary>The Bus Open Data Service region whose timetable includes the city.</summary>
    public string TimetableRegion { get; init; } = "yorkshire";
}
