using GhostBus.Core.Recording;
using GhostBus.Core.Tracking;
using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Running;

/// <summary>Saves all the positions from a snapshot in one command, however many there are.</summary>
internal static class BusPositionWriter
{
    public static async Task WriteAsync(
        GhostBusDb db, Guid runId, FeedSnapshot snapshot, IReadOnlyList<BusState> buses, CancellationToken ct)
    {
        if (buses.Count == 0)
        {
            return;
        }

        // The tracker's state holds the matched trip. What the bus reported is needed to rebuild it later.
        var positions = snapshot.Positions.ToLookup(position => (position.VehicleId, position.RecordedAt));
        var reported = buses.Select(bus => positions[(bus.VehicleId, bus.RecordedAt)].First()).ToList();

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "BusPositions" ("RunId", "SnapshotAt", "VehicleId", "RecordedAt", "Location", "Bearing", "ReportedTripId",
                "ReportedServiceDate", "RouteId", "LineId", "AlongMetres", "Status", "DelaySeconds")
            SELECT {runId}, {snapshot.TakenAt}, bus.vehicle, bus.recorded, ST_SetSRID(ST_MakePoint(bus.lon, bus.lat), 4326), bus.bearing,
                bus.trip, bus.service_date, bus.route, bus.line, bus.along, bus.status, bus.delay
            FROM unnest(
                {buses.Select(bus => bus.VehicleId).ToArray()}::text[],
                {buses.Select(bus => bus.RecordedAt).ToArray()}::timestamptz[],
                {buses.Select(bus => bus.Point.Lon).ToArray()}::double precision[],
                {buses.Select(bus => bus.Point.Lat).ToArray()}::double precision[],
                {buses.Select(bus => bus.Bearing).ToArray()}::double precision[],
                {reported.Select(position => position.TripId).ToArray()}::text[],
                {reported.Select(position => position.ServiceDate).ToArray()}::date[],
                {buses.Select(bus => bus.Trip?.RouteId).ToArray()}::text[],
                {buses.Select(bus => bus.Trip?.LineId).ToArray()}::text[],
                {buses.Select(bus => bus.AlongMetres).ToArray()}::double precision[],
                {buses.Select(bus => bus.Status.ToString()).ToArray()}::text[],
                {buses.Select(bus => (int?)bus.Delay?.TotalSeconds).ToArray()}::integer[])
                AS bus(vehicle, recorded, lon, lat, bearing, trip, service_date, route, line, along, status, delay)
            """, ct);
    }
}
