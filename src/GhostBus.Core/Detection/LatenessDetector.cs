using System.Globalization;
using GhostBus.Core.Tracking;

namespace GhostBus.Core.Detection;

/// <summary>Raises an alert while a bus is very late.</summary>
public sealed class LatenessDetector(TrackingOptions options)
{
    private readonly Dictionary<string, Alert> _open = [];

    /// <summary>Returns only alerts that are new or have changed.</summary>
    public IReadOnlyList<Alert> Update(IReadOnlyCollection<BusState> buses, DateTimeOffset now)
    {
        var changes = new List<Alert>();
        var stillLate = new HashSet<string>();
        foreach (var bus in buses.Where(bus => bus.Trip is not null))
        {
            var id = IdFor(bus);
            var open = _open.GetValueOrDefault(id);
            if (!IsVeryLate(bus, wasVeryLate: open is not null))
            {
                continue;
            }

            stillLate.Add(id);
            var current = open;
            if (bus.Delay is { } delay)
            {
                var message = string.Create(CultureInfo.InvariantCulture, $"{(int)delay.TotalMinutes} min late");
                if (message != open?.Message)
                {
                    current = open is null ? Raise(id, bus, message, now) : open with { Message = message, Location = bus.Point };
                }
            }

            if (current != open)
            {
                _open[id] = current!;
                changes.Add(current!);
            }
        }

        foreach (var ended in _open.Values.Where(alert => !stillLate.Contains(alert.Id)).ToList())
        {
            _open.Remove(ended.Id);
            changes.Add(ended.Close(AlertOutcome.Resolved, now));
        }

        return changes;
    }

    /// <summary>
    /// An open alert closes only once the bus is clearly back under the limit, so it does not flicker.
    /// A diverted bus has no delay to judge, so it keeps the alert it had.
    /// </summary>
    private bool IsVeryLate(BusState bus, bool wasVeryLate) => bus.Delay is { } delay
        ? delay > (wasVeryLate ? options.VeryLateAfter - options.VeryLateMargin : options.VeryLateAfter)
        : wasVeryLate;

    private static string IdFor(BusState bus) => string.Create(CultureInfo.InvariantCulture,
        $"late:{bus.Trip!.Key.ServiceDate:yyyy-MM-dd}:{bus.Trip.Key.TripId}:{bus.VehicleId}");

    private static Alert Raise(string id, BusState bus, string message, DateTimeOffset now) => new(
        id, AlertKind.VeryLate, bus.Trip!.RouteId, bus.Trip.RouteName, message, bus.Point, now, ClosedAt: null,
        AlertOutcome.Open, bus.Trip.Key, [bus.VehicleId]);
}
