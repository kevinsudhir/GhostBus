using System.Globalization;
using GhostBus.Core.Timetables;

namespace GhostBus.Core.Tests.Timetables;

public class ServiceTimeTests
{
    [Theory]
    [InlineData("2026-06-10", "08:00:00", "2026-06-10T07:00Z")] // Summer
    [InlineData("2026-12-09", "08:00:00", "2026-12-09T08:00Z")] // Winter
    [InlineData("2026-12-09", "25:10:00", "2026-12-10T01:10Z")] // After midnight
    [InlineData("2026-03-29", "08:00:00", "2026-03-29T07:00Z")] // Clocks go forward
    [InlineData("2026-10-25", "08:00:00", "2026-10-25T08:00Z")] // Clocks go back
    [InlineData("2026-10-24", "25:10:00", "2026-10-25T00:10Z")] // After midnight on that night
    public void Converts_timetable_time(string date, string time, string expectedUtc)
    {
        Assert.True(ServiceTime.TryParse(time, out var parsed));

        var actual = ServiceTime.ToUtc(DateOnly.Parse(date, CultureInfo.InvariantCulture), parsed);

        Assert.Equal(TestTrips.Utc(expectedUtc), actual);
        Assert.Equal(TimeSpan.Zero, actual.Offset);
    }

    [Theory]
    [InlineData("8:05:30", 8, 5, 30)]
    [InlineData(" 08:05:30 ", 8, 5, 30)]
    [InlineData("27:59:59", 27, 59, 59)]
    public void Reads_valid_times(string text, int hours, int minutes, int seconds)
    {
        Assert.True(ServiceTime.TryParse(text, out var time));
        Assert.Equal(new TimeSpan(hours, minutes, seconds), time);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("08:00")]
    [InlineData("08:60:00")]
    [InlineData("08:00:60")]
    [InlineData("-1:00:00")]
    [InlineData("eight")]
    public void Rejects_invalid_times(string? text) => Assert.False(ServiceTime.TryParse(text, out _));
}
