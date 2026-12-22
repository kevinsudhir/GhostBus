namespace GhostBus.Core.Timetables;

public sealed class InMemoryTimetable : ITimetable
{
    private static readonly TimeSpan MaxEarly = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan MaxLate = TimeSpan.FromMinutes(60);

    private readonly TripPlan[] _byStart;
    private readonly ILookup<string, TripPlan> _byTripId;

    public InMemoryTimetable(IEnumerable<TripPlan> trips)
    {
        _byStart = [.. trips.OrderBy(trip => trip.Start)];
        _byTripId = _byStart.ToLookup(trip => trip.Key.TripId);
    }

    public TripPlan? Find(string tripId, DateOnly? serviceDate, DateTimeOffset now) =>
        _byTripId[tripId].FirstOrDefault(trip => serviceDate is { } date
            ? trip.Key.ServiceDate == date
            : trip.Start - MaxEarly <= now && now <= trip.End + MaxLate);

    public IReadOnlyList<TripPlan> StartingBetween(DateTimeOffset from, DateTimeOffset until)
    {
        var first = IndexOfFirstStart(from);
        var end = IndexOfFirstStart(until);
        return end > first ? _byStart[first..end] : [];
    }

    /// <summary>Binary search for the first trip that starts at or after a time.</summary>
    private int IndexOfFirstStart(DateTimeOffset time)
    {
        var (low, high) = (0, _byStart.Length);
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (_byStart[middle].Start < time)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
