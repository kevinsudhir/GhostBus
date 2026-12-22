using System.Diagnostics.Metrics;

namespace GhostBus.Web;

/// <summary>Numbers that show whether the application is healthy. View them with dotnet-counters, under "GhostBus".</summary>
internal static class GhostBusMetrics
{
    private static readonly Meter Meter = new("GhostBus");

    public static readonly Histogram<double> SnapshotTime =
        Meter.CreateHistogram<double>("ghostbus.snapshot.time", "ms", "Time to process and save one snapshot");

    public static readonly Gauge<int> Buses = Meter.CreateGauge<int>("ghostbus.buses", description: "Buses being tracked");

    public static readonly Gauge<double> MatchedShare =
        Meter.CreateGauge<double>("ghostbus.buses.matched", description: "Share of buses matched to a trip, from 0 to 1");

    public static readonly Gauge<int> OpenAlerts = Meter.CreateGauge<int>("ghostbus.alerts.open", description: "Alerts that are open");
}
