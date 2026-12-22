using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Detection;

/// <summary>
/// Remembers which timetabled journeys have had a bus. Uses the journey itself instead of its trip ID,
/// because timetables sometimes list one journey twice.
/// </summary>
internal sealed class SeenJourneys(TrackingOptions options)
{
    private static readonly TimeSpan RememberFor = TimeSpan.FromHours(3);

    private readonly Dictionary<string, DateTimeOffset> _endByJourney = [];

    public void Add(IEnumerable<BusState> buses, DateTimeOffset now)
    {
        foreach (var bus in buses)
        {
            // Buses can be given their next trip long before it starts, which does not show that it ran.
            if (bus.Trip is { } trip && bus.RecordedAt >= trip.Start - options.GhostLookBack)
            {
                _endByJourney[trip.JourneyKey] = trip.End;
            }
        }

        foreach (var journey in _endByJourney.Where(journey => journey.Value < now - RememberFor).ToList())
        {
            _endByJourney.Remove(journey.Key);
        }
    }

    public bool Contains(TripPlan trip) => _endByJourney.ContainsKey(trip.JourneyKey);
}
