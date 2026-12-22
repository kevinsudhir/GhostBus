using GhostBus.Core.Detection;
using GhostBus.Core.Timetables;
using GhostBus.Core.Tracking;
using static GhostBus.Core.Tests.Detection.TestBuses;
using static GhostBus.Core.Tests.Timetables.TestTrips;

namespace GhostBus.Core.Tests.Detection;

public class LatenessDetectorTests
{
    private static readonly TripPlan Trip1 = Trip("t1", "2026-12-09", ("08:00:00", 0), ("08:40:00", 8000));
    private static readonly DateTimeOffset DueHalfway = Utc("2026-12-09T08:20Z");

    private readonly LatenessDetector _detector = new(new TrackingOptions());

    [Fact]
    public void Very_late_bus_raises_one_alert()
    {
        var alert = Assert.Single(Update(Late(18.5)));

        Assert.Equal("late:2026-12-09:t1:bus1", alert.Id);
        Assert.Equal((AlertKind.VeryLate, AlertOutcome.Open, "18 min late"), (alert.Kind, alert.Outcome, alert.Message));
        Assert.Equal(("r49", "49", Trip1.Key), (alert.RouteId, alert.RouteName, alert.Trip));
        Assert.Equal(["bus1"], alert.VehicleIds);
        Assert.Equal((DueHalfway.AddMinutes(18.5), null), (alert.RaisedAt, alert.ClosedAt));

        Assert.Empty(Update(Late(18.6)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public void Bus_that_is_not_very_late_raises_nothing(double minutes) => Assert.Empty(Update(Late(minutes)));

    [Fact]
    public void Message_follows_the_delay_but_the_alert_stays_the_same()
    {
        var raised = Assert.Single(Update(Late(18)));
        var changed = Assert.Single(Update(Late(20)));

        Assert.Equal("20 min late", changed.Message);
        Assert.Equal((raised.Id, raised.RaisedAt), (changed.Id, changed.RaisedAt));
    }

    [Fact]
    public void Alert_closes_when_the_bus_recovers()
    {
        Update(Late(18));

        var closed = Assert.Single(Update(Late(12)));

        Assert.Equal((AlertOutcome.Resolved, DueHalfway.AddMinutes(12)), (closed.Outcome, closed.ClosedAt));
        Assert.Empty(Update(Late(12)));
    }

    [Fact]
    public void Alert_does_not_flicker_around_the_limit()
    {
        Update(Late(15.1));

        Assert.All(Update(Late(14.5)), alert => Assert.Equal(AlertOutcome.Open, alert.Outcome));
    }

    [Fact]
    public void Diverted_bus_keeps_its_alert()
    {
        Update(Late(18));

        Assert.Empty(Update(OffRoute(Late(19))));
    }

    [Fact]
    public void Alert_closes_when_the_bus_disappears_or_loses_its_trip()
    {
        Update(Late(18), Late(18) with { VehicleId = "bus2" });

        var closed = Update(NotMatched(Late(18)));

        Assert.Equal(2, closed.Count);
        Assert.All(closed, alert => Assert.Equal(AlertOutcome.Resolved, alert.Outcome));
    }

    [Fact]
    public void Changing_trip_closes_the_old_alert_and_can_raise_a_new_one()
    {
        Update(Late(18));
        var next = Trip1 with { Key = new TripKey("t2", Trip1.Key.ServiceDate) };

        var alerts = Update(OnTrip("bus1", next, 4000, DueHalfway.AddMinutes(20)));

        Assert.Equal([("late:2026-12-09:t1:bus1", AlertOutcome.Resolved), ("late:2026-12-09:t2:bus1", AlertOutcome.Open)],
            alerts.Select(alert => (alert.Id, alert.Outcome)).Order());
    }

    private static BusState Late(double minutes) => OnTrip("bus1", Trip1, 4000, DueHalfway.AddMinutes(minutes));

    private IReadOnlyList<Alert> Update(params BusState[] buses) => _detector.Update(buses, buses[0].RecordedAt);
}
