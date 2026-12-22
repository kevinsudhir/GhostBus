using System.Globalization;

namespace GhostBus.Core.Timetables;

/// <summary>
/// Converts timetable times to real moments. A service day can run past midnight, so timetables
/// contain times such as 25:10:00, which means ten past one the next morning.
/// </summary>
public static class ServiceTime
{
    private static readonly TimeZoneInfo UkTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    /// <summary>
    /// The GTFS standard counts from twelve hours before noon, not from midnight. The two differ on
    /// the days the clocks change, and counting from noon keeps daytime services at the right time.
    /// </summary>
    public static DateTimeOffset ToUtc(DateOnly serviceDate, TimeSpan timetableTime)
    {
        var noon = serviceDate.ToDateTime(new TimeOnly(12, 0));
        var noonUtc = new DateTimeOffset(noon, UkTime.GetUtcOffset(noon)).ToUniversalTime();

        return noonUtc.AddHours(-12) + timetableTime;
    }

    /// <summary>Reads a time written as H:MM:SS, where the hour can be above 23.</summary>
    public static bool TryParse(string? text, out TimeSpan time)
    {
        time = default;
        var parts = text?.Trim().Split(':');
        if (parts is not [var hourText, var minuteText, var secondText]
            || !TryReadNumber(hourText, out var hours)
            || !TryReadNumber(minuteText, out var minutes)
            || !TryReadNumber(secondText, out var seconds)
            || minutes > 59
            || seconds > 59)
        {
            return false;
        }

        time = new TimeSpan(hours, minutes, seconds);
        return true;
    }

    private static bool TryReadNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
}
