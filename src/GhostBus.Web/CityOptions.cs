using System.ComponentModel.DataAnnotations;

namespace GhostBus.Web;

public sealed record CityOptions
{
    [Required]
    public string Name { get; init; } = "Leeds";

    /// <summary>The Bus Open Data Service region whose timetable includes the city.</summary>
    [Required]
    public string TimetableRegion { get; init; } = "yorkshire";
}
