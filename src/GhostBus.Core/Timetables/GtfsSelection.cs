using System.IO.Compression;
using GhostBus.Core.Geo;

namespace GhostBus.Core.Timetables;

internal sealed record GtfsTrip(
    string TripId, string RouteId, string ServiceId, string Headsign, int Direction, string ShapeId, IReadOnlyList<DateOnly> Dates);

/// <summary>Finds the bus trips that run on the wanted dates and call at least once in the city.</summary>
internal static class GtfsSelection
{
    private static readonly string[] Weekdays =
        ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"]; // In DayOfWeek order.

    public static Dictionary<string, GtfsTrip> FindTrips(ZipArchive archive, CityArea area, DateOnly from, DateOnly to)
    {
        var serviceDates = ReadServiceDates(archive, from, to);
        var tripsInCity = FindTripsCallingInCity(archive, area);
        var otherRoutes = FindRoutesThatAreNotBuses(archive);
        var selected = new Dictionary<string, GtfsTrip>();

        using var trips = GtfsTable.Open(archive, "trips.txt");
        var (tripId, routeId, serviceId) = (trips.Required("trip_id"), trips.Required("route_id"), trips.Required("service_id"));
        var (headsign, direction, shapeId) = (trips.Optional("trip_headsign"), trips.Optional("direction_id"), trips.Optional("shape_id"));
        while (trips.Read())
        {
            var id = trips.Text(tripId);
            if (tripsInCity.Contains(id)
                && !otherRoutes.Contains(trips.Text(routeId))
                && serviceDates.TryGetValue(trips.Text(serviceId), out var dates))
            {
                selected[id] = new GtfsTrip(id, trips.Text(routeId), trips.Text(serviceId), trips.Text(headsign),
                    trips.Text(direction) == "1" ? 1 : 0, trips.Text(shapeId), [.. dates]);
            }
        }

        return selected;
    }

    /// <summary>
    /// Timetables also list trams, ferries and long-distance coaches. They are not in the live bus feed,
    /// so every one of them would look like a missing bus.
    /// </summary>
    private static HashSet<string> FindRoutesThatAreNotBuses(ZipArchive archive)
    {
        var found = new HashSet<string>();

        using var routes = GtfsTable.Open(archive, "routes.txt");
        var (routeId, type) = (routes.Required("route_id"), routes.Required("route_type"));
        while (routes.Read())
        {
            // 3 is a bus. The extended types from 700 to 716 are kinds of bus, such as school buses.
            if (routes.Integer(type) is not (3 or (>= 700 and <= 716)))
            {
                found.Add(routes.Text(routeId));
            }
        }

        return found;
    }

    /// <summary>
    /// The regular weekly calendar, adjusted by its exceptions. Exceptions remove services on bank
    /// holidays and add special ones.
    /// </summary>
    private static Dictionary<string, SortedSet<DateOnly>> ReadServiceDates(ZipArchive archive, DateOnly from, DateOnly to)
    {
        var dates = new Dictionary<string, SortedSet<DateOnly>>();

        using var calendar = GtfsTable.OpenIfPresent(archive, "calendar.txt");
        using var exceptions = GtfsTable.OpenIfPresent(archive, "calendar_dates.txt");
        if (calendar is null && exceptions is null)
        {
            throw new InvalidDataException("The timetable has neither a calendar.txt nor a calendar_dates.txt file.");
        }

        if (calendar is not null)
        {
            var (service, start, end) = (calendar.Required("service_id"), calendar.Required("start_date"), calendar.Required("end_date"));
            var weekdays = Weekdays.Select(calendar.Required).ToArray();
            while (calendar.Read())
            {
                var first = Later(calendar.Date(start), from);
                var last = Earlier(calendar.Date(end), to);
                for (var date = first; date <= last; date = date.AddDays(1))
                {
                    if (calendar.Text(weekdays[(int)date.DayOfWeek]) == "1")
                    {
                        DatesFor(calendar.Text(service)).Add(date);
                    }
                }
            }
        }

        if (exceptions is not null)
        {
            var (service, day, type) = (exceptions.Required("service_id"), exceptions.Required("date"), exceptions.Required("exception_type"));
            while (exceptions.Read())
            {
                var date = exceptions.Date(day);
                if (date < from || date > to)
                {
                    continue;
                }

                if (exceptions.Text(type) == "1")
                {
                    DatesFor(exceptions.Text(service)).Add(date);
                }
                else
                {
                    DatesFor(exceptions.Text(service)).Remove(date);
                }
            }
        }

        return dates.Where(service => service.Value.Count > 0).ToDictionary();

        SortedSet<DateOnly> DatesFor(string serviceId)
        {
            if (!dates.TryGetValue(serviceId, out var found))
            {
                dates[serviceId] = found = [];
            }

            return found;
        }
    }

    private static HashSet<string> FindTripsCallingInCity(ZipArchive archive, CityArea area)
    {
        var cityStops = GtfsStops.Read(archive, (_, point) => area.Contains(point)).Keys.ToHashSet();
        var tripsInCity = new HashSet<string>();

        using var stopTimes = GtfsTable.Open(archive, "stop_times.txt");
        var (tripId, stopId) = (stopTimes.Required("trip_id"), stopTimes.Required("stop_id"));
        while (stopTimes.Read())
        {
            if (cityStops.Contains(stopTimes.Text(stopId)))
            {
                tripsInCity.Add(stopTimes.Text(tripId));
            }
        }

        return tripsInCity;
    }

    private static DateOnly Later(DateOnly a, DateOnly b) => a > b ? a : b;

    private static DateOnly Earlier(DateOnly a, DateOnly b) => a < b ? a : b;
}
