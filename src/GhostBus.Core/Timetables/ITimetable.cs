namespace GhostBus.Core.Timetables;

public interface ITimetable
{
    /// <summary>
    /// Finds a trip. Live data sometimes leaves out the service date, in which case the trip
    /// must be running around <paramref name="now"/>.
    /// </summary>
    TripPlan? Find(string tripId, DateOnly? serviceDate, DateTimeOffset now);

    /// <summary>
    /// Trips that start from <paramref name="from"/> up to, but not including, <paramref name="until"/>,
    /// in start order.
    /// </summary>
    IReadOnlyList<TripPlan> StartingBetween(DateTimeOffset from, DateTimeOffset until);
}
