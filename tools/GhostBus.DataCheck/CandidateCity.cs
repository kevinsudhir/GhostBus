using GhostBus.Core.Geo;

namespace GhostBus.DataCheck;

/// <summary>A city to compare, with the BODS region whose timetable covers it.</summary>
internal sealed record CandidateCity(string Name, string Region, CityArea Area)
{
    public static readonly IReadOnlyList<CandidateCity> All =
    [
        new("leeds", "yorkshire", new CityArea(53.73, -1.72, 53.90, -1.40)),
        new("manchester", "north_west", new CityArea(53.40, -2.40, 53.57, -2.08)),
        new("birmingham", "west_midlands", new CityArea(52.395, -2.06, 52.565, -1.74)),
    ];

    public static CandidateCity Find(string name) =>
        All.FirstOrDefault(city => city.Name == name)
        ?? throw new ArgumentException($"Unknown city '{name}'. Choose from: {string.Join(", ", All.Select(city => city.Name))}.");
}
