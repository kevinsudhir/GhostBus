# Live Bus Map Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a live map of Leeds buses that shows lateness, bunching and possible ghost buses, with a rush-hour replay and a one-command demo.

**Architecture:** One ASP.NET Core application reads position snapshots from either the live BODS feed or a recording. A plain C# engine (`CityTracker`) turns each snapshot into bus states and alerts; the web layer stores and streams the results. A React map animates them.

**Tech Stack:** .NET 10, ASP.NET Core, EF Core, PostgreSQL + PostGIS, SignalR, React, TypeScript, Vite, MapLibre, xUnit, Testcontainers, Vitest, Playwright, Docker Compose, GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-12-22-live-bus-map-design.md`

## Before starting

| Needed | By | Who |
|---|---|---|
| .NET 10 SDK (only .NET 7 is installed today) | Task 1 | Project owner installs |
| BODS account and API key | Task 4 | Project owner registers |
| Docker Desktop, AMD64 version, with WSL 2 (neither installed today) | Task 10 | Project owner installs |

Tasks 5–9 do not need the key, so they can continue while it is being arranged. Do not start Task 10 until the Task 4 decision is recorded.

## Global Constraints

- Backend targets `net10.0`; nullable reference types on; warnings are errors.
- `GhostBus.Core` never reads the system clock, database, network or web framework. Time always arrives in `FeedSnapshot.TakenAt`.
- Times are stored in UTC and shown in UK time (`Europe/London`).
- User-facing wording is "possible ghost", "no sign of this bus" or "unclear". Never "cancelled".
- All limits live in `TrackingOptions` with the spec's defaults (Task 5).
- The BODS key comes only from the `BODS_API_KEY` environment variable and is never logged or committed.
- Every status has its own shape as well as colour.
- Map credits always visible: OpenFreeMap, OpenMapTiles, OpenStreetMap, Bus Open Data Service.
- Use current stable package versions compatible with .NET 10.

## Engineering Standards

- **Dependencies point inwards:** `GhostBus.Web` depends on `GhostBus.Core`, never the reverse. A test enforces this.
- **Two projects, not four:** business rules in Core; database, feeds and API in Web. Extra Application and Infrastructure projects would add files without adding separation here. The README explains this choice.
- **No pass-through layers:** use EF Core directly in the stores, with no generic repository. Add an interface only where there are two implementations or a test needs one.
- **API:** thin endpoints, DTOs separate from database entities, correct status codes, errors as Problem Details, OpenAPI documentation.
- **Async:** every database and network call is async and passes its `CancellationToken`.
- **Settings:** bound to typed options and validated at start-up, so a bad value stops the application with a clear message.
- **Logging:** structured logs with run ID and snapshot time; metrics for buses tracked, share matched, open alerts and snapshot processing time.
- **Git:** one branch and pull request per task, small commits with `feat:`, `fix:`, `test:` or `docs:` prefixes, and CI passing before merge.

## Memory Budget

The development PC has 16 GB of RAM, often with only 2-3 GB free.

- **WSL 2 is capped at 3 GB** in the owner's `.wslconfig`.
- **Day-to-day development runs only the database in Docker.** The .NET application and UI run directly on Windows.
- **Container limits in Compose:** database 512 MB (`shared_buffers` 128 MB), application 512 MB.
- **Application:** workstation garbage collection; load only the city's trips for three days; keep only current buses and the last 60 minutes of unmatched positions in memory. The timetable import streams its files.
- **Tests:** one shared database container per test run, with a separate database per test class. Run .NET, UI and browser tests one after another locally; CI runs them in parallel.
- **Check in Task 17:** the full demo stays within both container limits for 30 minutes without restarting.

## Review Focus

1. **Bank holidays:** a trip removed by a calendar exception (such as Christmas Day) must not become a ghost. → Task 3
2. **Duplicate timetable entries:** the same journey listed twice under different IDs must not create a ghost when one copy is matched. → Task 8
3. **Broken feed response:** a web page or empty body returned with a success code counts as a failed update, not "zero buses". → Task 4
4. **Laptop wakes from sleep:** the map must fetch a fresh picture instead of animating hours of missed movement. → Task 13
5. **Wrong API key:** the screen must explain the problem instead of showing an empty map. → Task 12

## File Structure

```text
src/GhostBus.Core/
  Geo/            GeoPoint, GeoMath, RouteLine
  Timetables/     ServiceTime, TripPlan, ITimetable, InMemoryTimetable, GtfsReader
  Tracking/       TrackingOptions, PositionFilter, TripMatcher, DelayCalculator, BusState
  Detection/      Alert, LatenessDetector, BunchingDetector, FeedHealth, GhostDetector
  Recording/      FeedSnapshot, RecordingFile, SyntheticRecording
  CityTracker.cs
src/GhostBus.Web/
  Data/           GhostBusDb, entities, migrations
  Timetables/     TimetableStore, TimetableUpdateService
  Collection/     IPositionSource, BodsClient, BodsPositionSource, RecordingPositionSource
  Running/        RunProcessor, TrackingService, RetentionService
  Live/           CityHub, LiveState, live DTOs and endpoints
  History/        replay and route endpoints, DailySummaryBuilder
src/ghostbus-ui/src/
  live/  map/  replay/  routes/  shared/
tools/GhostBus.DataCheck/
tests/GhostBus.Core.Tests/   tests/GhostBus.Web.Tests/   tests/e2e/
data/demo/                   recording and trimmed timetable
docs/decisions/              short decision records
```

---

## Part 1: Foundations and data check

### Task 1: Solution, checks and route geometry

**Files:** Create `GhostBus.slnx`, `Directory.Build.props`, `.gitignore`, `.editorconfig`, `.github/workflows/ci.yml`, `src/GhostBus.Core/Geo/*.cs`; Test `tests/GhostBus.Core.Tests/Geo/RouteLineTests.cs`

**Produces:**
```csharp
public readonly record struct GeoPoint(double Lat, double Lon);
public static class GeoMath { public static double DistanceMetres(GeoPoint a, GeoPoint b); }
public readonly record struct LineMatch(double AlongMetres, double OffsetMetres);
public sealed class RouteLine {
    public RouteLine(IReadOnlyList<GeoPoint> points);      // at least 2 points, else ArgumentException
    public IReadOnlyList<GeoPoint> Points { get; }
    public IReadOnlyList<double> CumulativeMetres { get; }
    public double LengthMetres { get; }
    public LineMatch Nearest(GeoPoint point, double? previousAlong = null);
    public GeoPoint PointAt(double alongMetres);           // clamped to the ends
    public IReadOnlyList<LineMatch> PassesNear(GeoPoint point);
    public LineMatch? Continue(GeoPoint point, double previousAlong, double maxAdvance, double maxOffset); // added in Task 6
}
```

- [ ] **Step 1:** Run `git init`, create the solution with the Core and Core.Tests projects, and add .NET build, test, format check (`dotnet format --verify-no-changes`) and a coverage report to CI for pushes and pull requests. Turn on the recommended .NET analyzers, and add Dependabot for NuGet and GitHub Actions. npm is added in Task 13, once the UI exists.
- [ ] **Step 2: Write the failing tests**

```csharp
static readonly GeoPoint A = new(53.80, -1.55), B = new(53.81, -1.55), Mid = new(53.805, -1.55);

[Fact] public void Length_is_in_metres() => Assert.Equal(1112, new RouteLine([A, B]).LengthMetres, tolerance: 1.0);

[Fact] public void Offset_measures_distance_from_the_line() {
    var m = new RouteLine([A, B]).Nearest(new GeoPoint(53.805, -1.547));
    Assert.Equal(556, m.AlongMetres, tolerance: 2.0);
    Assert.InRange(m.OffsetMetres, 190, 205);
}

[Theory] // out and back along the same street
[InlineData(null, 556)] [InlineData(300.0, 556)] [InlineData(1500.0, 1668)]
public void Repeated_street_uses_the_point_that_continues_the_journey(double? previous, double expected) =>
    Assert.Equal(expected, new RouteLine([A, B, A]).Nearest(Mid, previous).AlongMetres, tolerance: 2.0);
```

Also `Core_does_not_reference_web_or_database_packages`: the Core assembly references nothing starting with `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore` or `Npgsql`.

- [ ] **Step 3:** Run `dotnet test`. Expected: FAIL, types missing.
- [ ] **Step 4: Implement.** Use haversine distance with radius 6,371,000 m. `Nearest` finds each separate pass of the line near the point: the places where the line stops approaching and starts moving away, within 50 m of the best offset, keeping only the closest of any within 200 m of each other along the line. With no previous value it returns the lowest `AlongMetres`; otherwise it returns the smallest `AlongMetres` that is at least `previousAlong - 50`, then the largest that is at least `previousAlong - 200`, then the best offset.
- [ ] **Step 5:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 6:** Commit `feat: add solution and route geometry`.

### Task 2: Timetable times and trips

**Files:** Create `src/GhostBus.Core/Timetables/{ServiceTime,TripPlan,ITimetable,InMemoryTimetable}.cs`; Test `tests/GhostBus.Core.Tests/Timetables/`

**Consumes:** `RouteLine`, `GeoPoint`

**Produces:**
```csharp
public static class ServiceTime {
    public static DateTimeOffset ToUtc(DateOnly serviceDate, TimeSpan timetableTime);
    public static bool TryParse(string? text, out TimeSpan time);     // H:MM:SS, hours may exceed 23
}
public readonly record struct TripKey(string TripId, DateOnly ServiceDate);
public sealed record StopCall(string StopId, string Name, GeoPoint Location, DateTimeOffset Due, double AlongMetres);
public sealed record TripPlan(TripKey Key, string RouteId, string RouteName, string OperatorId, int Direction,
    string Headsign, string LineId, RouteLine Line, IReadOnlyList<StopCall> Stops, bool StartsInCity) {
    public DateTimeOffset Start { get; }  public DateTimeOffset End { get; }
    public string JourneyKey { get; }     // operator | route name | direction | first stop | start time
    public DateTimeOffset DueAt(double alongMetres);
    public double AlongAt(DateTimeOffset time);
}
public interface ITimetable {
    TripPlan? Find(string tripId, DateOnly? serviceDate, DateTimeOffset now);
    IReadOnlyList<TripPlan> StartingBetween(DateTimeOffset from, DateTimeOffset until); // from inclusive, until exclusive
}
```

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData("2026-06-10", "08:00", "2026-06-10T07:00Z")]  // summer
[InlineData("2026-12-09", "25:10", "2026-12-10T01:10Z")]  // after midnight
[InlineData("2026-03-29", "08:00", "2026-03-29T07:00Z")]  // clocks go forward
[InlineData("2026-10-25", "08:00", "2026-10-25T08:00Z")]  // clocks go back
[InlineData("2026-10-24", "25:10", "2026-10-25T00:10Z")]  // after midnight on that night
public void Converts_timetable_time(string date, string time, string expectedUtc) { /* parse, call ToUtc, assert equal */ }
```

Also, using a trip with stops due 08:00 at 0 m and 08:10 at 2,000 m:
  - `DueAt(1000)` is 08:05, and `AlongAt(08:05)` is 1,000.
  - `AlongAt(07:50)` is 0, and `AlongAt(09:00)` is 2,000.
  - `Find("t1", null, 00:30)` returns yesterday's service when that trip runs 23:50–24:50.
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3: Implement.** Service time counts from UK noon minus 12 hours. Parse hours above 23 by hand. Without a service date, `Find` picks the date whose trip window (30 minutes early to 60 minutes late) contains `now`.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: add timetable model`.

### Task 3: Read GTFS timetables

**Files:** Create `src/GhostBus.Core/Timetables/GtfsReader.cs`; Test `tests/GhostBus.Core.Tests/Timetables/GtfsReaderTests.cs`, fixture files in `tests/GhostBus.Core.Tests/Fixtures/gtfs-small/`

**Produces:**
```csharp
public readonly record struct CityArea(double MinLat, double MinLon, double MaxLat, double MaxLon) { public bool Contains(GeoPoint p); }
public sealed record GtfsReadResult(IReadOnlyList<TripPlan> Trips, int SkippedTrips);
public static class GtfsReader {
    public static GtfsReadResult Read(string zipPath, CityArea area, DateOnly from, DateOnly to);
    public static void WriteTrimmed(string sourceZip, string targetZip, CityArea area, DateOnly from, DateOnly to);
}
```

- [ ] **Step 1: Write the failing tests** against a fixture with one route in the city, one outside, and one passing through:
  - `Keeps_only_trips_with_a_stop_in_the_city`
  - `StartsInCity_is_false_when_the_first_stop_is_outside`
  - `Removed_calendar_date_produces_no_trip` (`exception_type` 2 on 2026-12-25)
  - `Added_calendar_date_produces_a_trip` (`exception_type` 1)
  - `Missing_shape_joins_the_stops`
  - `Trip_with_fewer_than_two_stops_is_skipped_and_counted`
  - `Stop_without_a_time_is_interpolated_by_distance`
  - `Stop_distances_never_decrease_along_a_trip`
  - `Trimmed_file_reads_back_to_the_same_trips`
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3: Implement** with CsvHelper, streaming `stop_times.txt` and `shapes.txt` instead of loading them whole. Use departure time for the first stop and arrival time for the rest. `LineId` is a hash of the line's points, so identical lines are shared.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: read GTFS timetables`.

### Task 4: Data check, and the decision to continue

**Files:** Create `src/GhostBus.Core/Recording/{FeedSnapshot,RecordingFile}.cs`, `src/GhostBus.Web/Collection/BodsClient.cs`, `tools/GhostBus.DataCheck/Program.cs`, `docs/data-check.md`; Test `tests/GhostBus.Core.Tests/Recording/RecordingFileTests.cs`, `tests/GhostBus.Web.Tests/Collection/BodsClientTests.cs`

**Produces:**
```csharp
public sealed record RawPosition(string VehicleId, GeoPoint Point, double? Bearing, DateTimeOffset RecordedAt, string? TripId, DateOnly? ServiceDate);
public sealed record FeedSnapshot(DateTimeOffset TakenAt, bool Succeeded, IReadOnlyList<RawPosition> Positions);
public static class RecordingFile {                       // gzipped, one JSON snapshot per line
    public static IAsyncEnumerable<FeedSnapshot> ReadAsync(string path, CancellationToken ct = default);
    public static Task WriteAsync(string path, IAsyncEnumerable<FeedSnapshot> snapshots, CancellationToken ct = default);
}
public enum FeedProblem { None, KeyRejected, Unavailable, BadResponse }
public sealed record FeedResult(FeedSnapshot Snapshot, FeedProblem Problem);
public sealed class BodsClient(HttpClient http, string apiKey) {
    public Task<FeedResult> GetPositionsAsync(CityArea area, DateTimeOffset now, CancellationToken ct);
    public Task DownloadTimetableAsync(string region, string targetZip, CancellationToken ct);   // Leeds is in "yorkshire"
}
```

- [ ] **Step 1: Confirm the feed details.** With the owner signed in, read the BODS developer pages and record in `docs/data-check.md`: the GTFS-RT and timetable addresses, how the key is sent, the area filter format, request limits, and the terms for sharing recordings. These pages could not be read while planning, so do not rely on remembered addresses.
- [ ] **Step 2: Write the failing tests**
  - `Recording_round_trips_every_field`
  - `Reads_positions_from_a_feed_message`, built in the test from the GTFS-RT protobuf types
  - `Html_with_status_200_is_a_bad_response` and `Empty_body_is_a_bad_response`: `Succeeded` is false
  - `Status_401_or_403_means_key_rejected`
  - `Timeout_means_unavailable`
  - `Key_never_appears_in_logs`
- [ ] **Step 3:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 4: Implement** both classes. Create the `GhostBus.Web` and `GhostBus.Web.Tests` projects now; the tool references Core and Web. Add three tool commands:
  - `record --minutes 60 --out <file>` takes a snapshot every 20 seconds.
  - `trim --gtfs <zip> --date <date> --out <zip>` calls `GtfsReader.WriteTrimmed`.
  - `check --recording <file> --gtfs <zip>` prints the measurements below.
- [ ] **Step 5:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 6: Collect and measure** one daytime hour for the area `53.73,-1.72` to `53.90,-1.40`. Record in `docs/data-check.md`:

| Measurement | Continue if |
|---|---|
| Moving buses (over 100 m in 5 minutes) with a trip ID found in the timetable | At least 70% |
| Trips with a drawn line | Any share |
| Median time between new positions for a moving bus | 60 seconds or less |
| Vehicle IDs reporting from two places at once | Under 1% |
| Timetable download size and import time | Import finishes within 10 minutes |
| Terms allow sharing recordings publicly | Yes, or use the generated recording from Task 9 |

- [ ] **Step 7: Decide.** Compare Leeds, Manchester and Birmingham over the same period and choose the best. If all three fail, stop and return to the design with the owner. **Result: Leeds; see `docs/data-check.md`.**
- [ ] **Step 8:** Commit `feat: add data check` without the key or raw recordings.

---

## Part 2: The tracking engine

### Task 5: Filter and match positions

**Files:** Create `src/GhostBus.Core/Tracking/{TrackingOptions,PositionFilter,TripMatcher}.cs`; Test `tests/GhostBus.Core.Tests/Tracking/`

**Produces:**
```csharp
public enum FilterResult { Accepted, Duplicate, OutsideCity, TooOld, InFuture, ImpossibleJump }
public sealed class PositionFilter(TrackingOptions options) { public FilterResult Check(RawPosition p, DateTimeOffset now); }
public sealed class TripMatcher(ITimetable timetable, TrackingOptions options) { public TripPlan? Match(RawPosition p); }
```

`TrackingOptions` is a record with these defaults:

| Property | Default | Property | Default |
|---|---|---|---|
| `Area` | Leeds, as in Task 4 | `BunchDistanceMetres` | 300 |
| `MaxAge` | 5 min | `BunchDuration` | 2 min |
| `MaxFuture` | 1 min | `BunchMinPlannedGap` | 5 min |
| `MaxSpeedKmh` | 120 | `RouteEndMetres` | 500 |
| `KeepTripFor` | 5 min | `GhostWait` | 10 min |
| `OffRouteMetres` | 200 | `GhostLookBack` | 15 min |
| `EarlyAfter` | 1 min | `FollowOffsetMetres` | 50 |
| `LateAfter` | 5 min | `FollowDistanceMetres` | 500 |
| `VeryLateAfter` | 15 min | `FollowMinPositions` | 3 |
| `FadeAfter` | 2 min | `FeedPauseAfter` | 2 min |
| `RemoveAfter` | 5 min | `OperatorWindow` | 30 min |
| `OperatorMinShare` | 0.5 | `OperatorMinTrips` | 4 |
| `AtTerminusMetres` | 100 | `BunchApartFor` | 1 min |
| `VeryLateMargin` | 1 min | | |

- [ ] **Step 1: Write the failing tests**
  - Filter: one test per `FilterResult`. A jump of 5 km in 20 seconds is `ImpossibleJump`; 200 m in 20 seconds is accepted.
  - `Same_bus_and_timestamp_twice_counts_once`
  - `Trip_is_kept_for_five_minutes_after_the_id_disappears`: matched at 4:59, null at 5:01.
  - `Trip_is_not_kept_after_the_last_stop`: the last matched position was within 100 m of the line's end.
  - `Unknown_trip_id_is_not_matched`
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3:** Implement the signatures above.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: filter and match bus positions`.

### Task 6: Progress and lateness

**Files:** Create `src/GhostBus.Core/Tracking/{BusState,DelayCalculator}.cs`; Test `tests/GhostBus.Core.Tests/Tracking/DelayCalculatorTests.cs`

**Produces:**
```csharp
public enum BusStatus { NotMatched, OffRoute, Early, OnTime, Late, VeryLate }
public sealed record BusState(string VehicleId, GeoPoint Point, double? Bearing, DateTimeOffset RecordedAt,
    TripPlan? Trip, double? AlongMetres, BusStatus Status, TimeSpan? Delay);
public sealed class DelayCalculator(TrackingOptions options) {
    public BusState Calculate(RawPosition position, TripPlan? trip, BusState? previous);
    public BusStatus StatusFor(TimeSpan delay);
}
```

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData(-61, BusStatus.Early)]  [InlineData(-60, BusStatus.OnTime)] [InlineData(300, BusStatus.OnTime)]
[InlineData(301, BusStatus.Late)]   [InlineData(900, BusStatus.Late)]   [InlineData(901, BusStatus.VeryLate)]
public void Status_limits(int seconds, BusStatus expected) =>
    Assert.Equal(expected, new DelayCalculator(new TrackingOptions()).StatusFor(TimeSpan.FromSeconds(seconds)));
```

  - `Bus_halfway_at_0812_when_due_0805_is_seven_minutes_late`
  - `Bus_waiting_at_first_stop_before_departure_is_on_time`: within 100 m of the start, with zero delay.
  - `Bus_201_metres_from_the_line_is_off_route_with_no_delay`
  - `Previous_progress_is_ignored_when_the_trip_changes`
  - `Bus_on_a_route_that_crosses_itself_does_not_jump`: progress never moves back more than 200 m.
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3:** Implement the signatures above.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: calculate lateness`.

### Task 7: Very late and bunching alerts

**Files:** Create `src/GhostBus.Core/Detection/{Alert,LatenessDetector,BunchingDetector}.cs`; Test `tests/GhostBus.Core.Tests/Detection/`

**Produces:**
```csharp
public enum AlertKind { PossibleGhost, Bunching, VeryLate }
public enum AlertOutcome { Open, Resolved, StartedLate, Unclear, NoSignOfBus }
public sealed record Alert(string Id, AlertKind Kind, string RouteId, string RouteName, string Message, GeoPoint Location,
    DateTimeOffset RaisedAt, DateTimeOffset? ClosedAt, AlertOutcome Outcome, TripKey? Trip, IReadOnlyList<string> VehicleIds);
// Both detectors return only new or changed alerts.
public IReadOnlyList<Alert> Update(IReadOnlyCollection<BusState> buses, DateTimeOffset now);
```

IDs are built from facts, so processing the same data twice gives the same alert: `late:{date}:{tripId}:{vehicle}` and `bunch:{routeId}:{direction}:{lower vehicle}:{higher vehicle}:{unix start}`.

- [ ] **Step 1: Write the failing tests**
  - `Very_late_bus_raises_one_alert_and_closes_when_it_recovers`; its message is `18 min late`.
  - `Buses_together_for_two_minutes_raise_one_alert`: none at 1:59, one at 2:00; its message is `2 buses together`.
  - No bunching alert when the buses run in opposite directions, are planned 4 minutes apart, are 301 m apart, or are within 500 m of either end.
  - `Bunching_closes_when_the_buses_separate`
  - `Bunching_closes_when_one_bus_disappears`
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3:** Implement. Compare buses only within the same route and direction. The planned gap is the difference between the two trips' `DueAt` for the rear bus's position.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: detect very late and bunched buses`.

### Task 8: Possible ghost buses

**Files:** Create `src/GhostBus.Core/Detection/{FeedHealth,GhostDetector}.cs`; Test `tests/GhostBus.Core.Tests/Detection/{FeedHealth,GhostDetector}Tests.cs`

**Consumes:** `ITimetable`, `BusState`, `Alert`

**Produces:**
```csharp
public enum TripCheckResult { Seen, Unclear, PossibleGhost, StartedLate, NoSignOfBus }
public sealed record TripCheck(TripKey Trip, string RouteId, TripCheckResult Result, DateTimeOffset At);
public sealed record HealthState(bool FeedPaused, IReadOnlySet<string> PausedOperators);
public sealed class FeedHealth(ITimetable timetable, TrackingOptions options) {
    public HealthState Update(IReadOnlyCollection<BusState> accepted, DateTimeOffset now);
}
public sealed class GhostDetector(ITimetable timetable, TrackingOptions options) {
    public (IReadOnlyList<Alert> Alerts, IReadOnlyList<TripCheck> Checks) Update(
        IReadOnlyCollection<BusState> accepted, HealthState health, DateTimeOffset now);
}
```

- [ ] **Step 1: Write the failing feed health tests**
  - `Feed_pauses_after_two_minutes_without_new_positions`
  - `Operator_pauses_when_under_half_its_due_trips_are_matched`. Count trips that started 30 to 10 minutes ago, so each has reached its check time.
  - `Small_operator_uses_the_whole_day`: with fewer than 4 trips, paused until one has been matched.
  - `Operator_resumes_when_matching_recovers`
- [ ] **Step 2: Write the failing ghost tests** for a trip due at 08:00:

| Test | Expected |
|---|---|
| No bus by 08:10 | `PossibleGhost`, ID `ghost:{date}:{tripId}`, message `No sign of this bus` |
| No bus at 08:09:59 | Nothing yet |
| Matched bus seen at 07:50 | `Seen`, no alert |
| Matched bus appears at 08:14 | Alert closes as `StartedLate` |
| Unmatched bus followed the line by 08:10 | `Unclear`, no alert |
| Unmatched bus follows the line at 08:20 | Alert closes as `Unclear` |
| Unmatched bus crosses the line, or runs the other way | Still `PossibleGhost` |
| Scheduled end passes with no bus | Alert closes as `NoSignOfBus` |
| First data arrived at 07:46 | Trip never checked |
| Feed or operator paused at 08:10 | `Unclear`, no alert |
| Trip starts outside the city | Trip never checked |
| Same journey listed under two trip IDs, one matched | No alert |

- [ ] **Step 3:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 4: Implement.** Check one trip per `JourneyKey`. A bus follows the line when at least 3 unmatched positions in a row are within 50 m of it, progress never falls back by more than 50 m of GPS noise, and they cover at least 500 m, all since 15 minutes before the start. The alert's location is `Line.PointAt(AlongAt(now))`.
- [ ] **Step 5:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 6:** Commit `feat: detect possible ghost buses`.

### Task 9: The complete engine and a generated recording

**Files:** Create `src/GhostBus.Core/CityTracker.cs`, `src/GhostBus.Core/Recording/SyntheticRecording.cs`; Test `tests/GhostBus.Core.Tests/CityTrackerTests.cs`

**Produces:**
```csharp
public sealed record CityUpdate(DateTimeOffset At, IReadOnlyList<BusState> Changed, IReadOnlyList<string> Removed,
    IReadOnlyList<Alert> Alerts, IReadOnlyList<TripCheck> Checks, HealthState Health);
public sealed class CityTracker(ITimetable timetable, TrackingOptions options) {
    public CityUpdate Process(FeedSnapshot snapshot);
    public IReadOnlyCollection<BusState> Buses { get; }
    public IReadOnlyCollection<Alert> OpenAlerts { get; }
}
public sealed record TripScript(string TripId, bool NeverRuns = false, TimeSpan Delay = default, bool HideTripId = false);
public static class SyntheticRecording {
    public static IEnumerable<FeedSnapshot> Create(IReadOnlyList<TripPlan> trips, IReadOnlyList<TripScript> scripts,
        DateTimeOffset from, DateTimeOffset to, TimeSpan interval);
}
```

- [ ] **Step 1: Write the failing tests** using a generated two-hour city with 20 trips:
  - `One_missing_trip_gives_exactly_one_ghost`
  - `Two_bunched_trips_give_exactly_one_bunching_alert`
  - `Ten_minute_feed_outage_creates_no_ghosts`, using snapshots with `Succeeded` false.
  - `Processing_the_same_recording_twice_gives_identical_alerts`
  - `Repeated_snapshot_changes_nothing`
  - `Silent_bus_is_removed_after_five_minutes`
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3:** Implement, processing in the order filter → match → lateness → health → detectors.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: add tracking engine`.

---

## Part 3: The application

### Task 10: Database and timetable storage

**Files:** Create `src/GhostBus.Web/Data/*`, `src/GhostBus.Web/Timetables/{TimetableStore,TimetableUpdateService}.cs`, `docker-compose.yml` (database only); Test `tests/GhostBus.Web.Tests/Timetables/TimetableStoreTests.cs`

**Produces:**
```csharp
public sealed record LoadedTimetable(int VersionId, ITimetable Timetable);
public sealed class TimetableStore(GhostBusDb db, TimeProvider time) {
    public Task ImportAsync(string gtfsZip, CityArea area, DateOnly from, DateOnly to, CancellationToken ct);
    public Task<LoadedTimetable?> LoadAsync(DateOnly serviceDate, CancellationToken ct);   // null before the first import; trips ending from 3 hours before the day to those starting 30 hours into it
}
public enum RunKind { Live, Replay, DemoLoop }
```

Entities: `TimetableVersion`, `Route`, `Trip`, `TripStop`, `Stop`, `RouteLine` (PostGIS line), `Run`, `BusPosition` (PostGIS point), `TripStatus` and `Alert`. `DailyRouteSummary` is added in Task 16. Unique keys: `BusPosition` on run, vehicle and recorded time; `Alert` on run and alert ID; `TripStatus` on run, trip and service date.

- [ ] **Step 1: Write the failing tests**, run against a PostGIS container through Testcontainers:
  - `Imported_trips_load_back_unchanged`
  - `Failed_import_leaves_the_previous_version_active`, using a zip with a corrupt `stop_times.txt`.
  - `Old_versions_are_deleted_after_a_successful_import`, except versions still used by a stored run.
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3:** Implement with a bulk copy for trips and stops. Switch versions in one transaction. Run the update at 03:30 UK time, and at start-up if there is no active version.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: store timetables`.

### Task 11: Live, recorded and restarted runs

**Files:** Create `src/GhostBus.Web/Collection/{IPositionSource,BodsPositionSource,RecordingPositionSource}.cs`, `src/GhostBus.Web/Running/{RunProcessor,TrackingService,RetentionService}.cs`; Test `tests/GhostBus.Web.Tests/Running/`

**Produces:**
```csharp
public interface IPositionSource { IAsyncEnumerable<FeedResult> ReadAsync(CancellationToken ct); }
public sealed class RecordingPositionSource(string path, double? speed, TimeSpan warmUp, TimeProvider time) : IPositionSource; // null speed = no waiting
public interface IUpdateSink {
    Task BeginAsync(RunEntity run, ITimetable timetable, IReadOnlyCollection<BusState> buses, IReadOnlyCollection<Alert> openAlerts, CancellationToken ct); // a new picture, replacing any earlier one
    Task PublishAsync(CityUpdate update, FeedProblem problem, CancellationToken ct);
}
public sealed class RunProcessor { public Task RunAsync(Guid runId, IPositionSource source, IUpdateSink sink, CancellationToken ct); }
```

- [ ] **Step 1: Write the failing tests**
  - `Recording_gives_identical_stored_alerts_at_1x_and_60x`, using a fake clock.
  - `Restart_mid_run_duplicates_no_positions_or_alerts`: stop halfway, start a new processor on the same run, and compare with an uninterrupted run.
  - `Without_a_key_the_demo_starts`: one `Replay` run completes, then a `DemoLoop` run begins.
  - `Demo_warm_up_plays_without_waiting`: the first 30 minutes are processed immediately and not published, so visitors arrive at 08:00 with buses and alerts already on the map.
  - `Demo_loop_is_cleared_when_it_restarts`
  - `Failed_requests_wait_longer_each_time`: 20, 40, 80, then at most 120 seconds, each producing a snapshot with `Succeeded` false.
  - `Positions_older_than_seven_days_are_deleted_but_summaries_and_replay_runs_stay`
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3: Implement.** Save each update in one transaction before publishing it. To restart, feed the last 3 hours of stored positions through a new `CityTracker` without publishing, then close any stored open alert it did not recreate as `Unclear`. Start a new `Live` run at 04:00 UK time each day, after the 03:30 timetable update.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: process live and recorded runs`.

### Task 12: Live API

**Files:** Create `src/GhostBus.Web/Live/{CityHub,LiveState,LiveEndpoints,LiveDtos}.cs`, `src/GhostBus.Web/Program.cs`; Test `tests/GhostBus.Web.Tests/Live/`

**Produces** (JSON in camelCase, times as Unix seconds):
```csharp
public sealed record BusDto(string Id, double Lat, double Lon, double? Bearing, long At, string? RouteId, string? Route,
    string Status, int? DelaySec, double? Along, string? LineId);
public sealed record AlertDto(string Id, string Kind, string RouteId, string Route, string Message, double Lat, double Lon,
    long RaisedAt, long? ClosedAt, string Outcome, string[] BusIds, GhostPathDto? Ghost);
public sealed record GhostPathDto(string LineId, double[][] Schedule);          // [unix seconds, metres along] per stop
public sealed record LiveUpdateDto(long Seq, long At, BusDto[] Buses, string[] Removed, AlertDto[] Alerts, string? Notice);
public sealed record LiveSnapshotDto(long Seq, long At, long Now, string Mode, string City, double[] Bounds, BusDto[] Buses, IReadOnlyDictionary<string, FixDto[]> Recent, AlertDto[] Alerts, string? Notice);
public sealed record FixDto(long At, double Lat, double Lon, double? Along, string? LineId);
public sealed record LineDto(string Id, double[][] Points, double[] Metres);     // points are [lon, lat]
public sealed record BusDetailDto(BusDto Bus, string? Headsign, NextStopDto[] NextStops, double[][] Trail);
public sealed record NextStopDto(string Name, long Due);
```

| Address | Returns |
|---|---|
| Hub `/hubs/city` | Event `update` with `LiveUpdateDto`; method `GetSnapshot()` returning `LiveSnapshotDto` |
| `GET /api/lines/{id}` | `LineDto`, cacheable for a day |
| `GET /api/buses/{id}` | `BusDetailDto` with the next 5 stops and a 10-minute trail; 404 if unknown |
| `GET /health` | 200 when the database is reachable |

Notices, in exact words:
- Key rejected: `The bus data key was not accepted. Check BODS_API_KEY.`
- Feed paused: `Live data has stopped arriving. Ghost bus checks are paused.`
- Operators paused: `Ghost bus checks are paused for some operators because of data gaps.`
- Before the first data: `Getting the city ready. This can take a few minutes the first time.`

- [ ] **Step 1: Write the failing tests**
  - `Snapshot_then_updates_have_consecutive_numbers`
  - `Update_contains_only_changed_buses`
  - `Rejected_key_shows_its_notice`
  - `Mode_is_recorded_for_demo_and_live_with_a_key`
  - `Ghost_alert_includes_its_schedule`
  - `Unknown_bus_returns_404`, with a Problem Details body.
  - `Unexpected_error_returns_problem_details_without_internal_details`
  - `Invalid_settings_stop_the_application_with_a_clear_message`, using a negative bunching distance.
  - `Too_many_requests_returns_429`: more than 100 API requests in 10 seconds from one address. Route lines have their own limit of 1,000, because a first visit needs about 190.
- [ ] **Step 2:** Run `dotnet test`. Expected: FAIL.
- [ ] **Step 3:** Implement `LiveState` as the `IUpdateSink`. Turn on response compression, rate limiting, OpenAPI at `/openapi/v1.json`, structured logging and the metrics listed under Engineering Standards.
- [ ] **Step 4:** Run `dotnet test`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: stream live updates`.

### Task 13: The moving map

**Files:** Create the Vite app in `src/ghostbus-ui`, with `src/shared/types.ts`, `src/map/{lines,motion,BusMap,busLayers}.ts(x)`, `src/live/{liveStore,LivePage}.ts(x)`; Test `src/map/motion.test.ts`, `src/live/liveStore.test.ts`. Modify CI to run the UI checks, and Dependabot to cover npm.

**Produces:**
```ts
export type Fix = { at: number; lat: number; lon: number; along: number | null; lineId: string | null };
export function pointAlong(line: Line, metres: number): { lat: number; lon: number; bearing: number };
export function positionAt(fixes: Fix[], time: number, lineOf: (id: string) => Line | undefined): { lat: number; lon: number; bearing: number | null } | null;
export function ghostAt(ghost: GhostPath, time: number, line: Line): { lat: number; lon: number } | null;
export function applyUpdate(state: LiveState, update: LiveUpdate): LiveState | "resync";
```

- [ ] **Step 1: Write the failing tests**
  - `positionAt`: halfway in time gives halfway along the line, including around a corner.
  - `positionAt`: after the last fix it stays there and never moves ahead.
  - `positionAt`: when the line changes between fixes, it moves in a straight line.
  - `ghostAt`: returns null before the first stop time and after the last.
  - `applyUpdate`: an already-seen number is ignored, and a skipped number returns `"resync"`.
  - The store resyncs after reconnecting, and when the page becomes visible after more than 60 seconds hidden.
- [ ] **Step 2:** Run `npm test -- --run`. Expected: FAIL.
- [ ] **Step 3: Implement.** Draw at 60 seconds behind the server's time, estimated from each update's `at`. Move one GeoJSON source for buses and one for ghosts 15 times a second. Show buses as follows:

| Status | Colour | Shape |
|---|---|---|
| On time | Teal | Filled circle |
| Early | Blue | Triangle |
| Late | Amber | Diamond |
| Very late | Red | Square |
| Possible ghost | White, 45% opacity | Hollow circle |
| Off route | Purple | Cross |
| Not matched | Grey | Small dot |

Fade a bus after 2 minutes without an update. With reduced motion set, update positions once per server update. If the map style fails to load, use a plain dark background and still draw buses.
- [ ] **Step 4:** Run `npm test -- --run && npm run build`. Expected: PASS.
- [ ] **Step 5:** Run the app with the generated recording and confirm in a browser that buses turn corners along their routes and a ghost moves.
- [ ] **Step 6:** Commit `feat: add moving bus map`.

### Task 14: Alerts, bus details and route search

**Files:** Create `src/ghostbus-ui/src/live/{AlertPanel,BusPanel,RouteSearch,StatusBar,Legend}.tsx`; Test alongside as `*.test.tsx`

- [ ] **Step 1: Write the failing tests**
  - The status bar shows `312 buses · 41 late · 3 possible ghosts`. "Late" includes very late.
  - Recorded mode shows the label `Recorded data`; live mode shows `Live`.
  - The data age reads `Updated 12 seconds ago`, and any notice is announced to screen readers.
  - Selecting an alert with the keyboard moves the map and shows the reason. For a ghost: `Due to start at 08:12. No bus has been matched to this trip. It may not have run, or its tracker may not be working.`
  - Selecting a bus shows its route, lateness, next stops and trail. If it leaves the map, the panel says `This bus is no longer reporting.`
  - Searching `49` fades other routes; no match shows `No buses found on route 49.`
- [ ] **Step 2:** Run `npm test -- --run`. Expected: FAIL.
- [ ] **Step 3:** Implement. On screens under 700 px wide, the panel becomes a bottom drawer.
- [ ] **Step 4:** Run `npm test -- --run`. Expected: PASS.
- [ ] **Step 5:** Commit `feat: add alerts and bus details`.

### Task 15: Rush-hour replay

**Files:** Create `src/GhostBus.Web/History/ReplayEndpoints.cs`, `src/ghostbus-ui/src/replay/{replayClock,replayLoader,ReplayPage,Timeline}.ts(x)`; Test `tests/GhostBus.Web.Tests/History/ReplayTests.cs`, `src/ghostbus-ui/src/replay/*.test.ts`

| Address | Returns |
|---|---|
| `GET /api/replay/runs` | `{ id, date, from, to }[]`, newest first, completed runs only |
| `GET /api/replay/{runId}/alerts` | `AlertDto[]` |
| `GET /api/replay/{runId}/positions?from&to` | `{ id, route, lineId, points: [at, lat, lon, along, status][] }[]`; over 5 minutes returns 400 |

- [ ] **Step 1: Write the failing tests**
  - API: a chunk includes the last position before `from`, so buses do not appear suddenly. A 6-minute request returns 400. An unknown run returns 404.
  - Clock: at 20x, 1 real second advances 20 seconds. Pausing holds the time. Changing speed does not jump.
  - Loader: fetches the next chunk before it is needed, waits if it has not arrived, and drops old requests after a jump.
  - Timeline: arrow keys move 1 minute, and alert marks are shown.
- [ ] **Step 2:** Run `dotnet test` and `npm test -- --run`. Expected: FAIL.
- [ ] **Step 3:** Implement with speeds 1, 5, 20 and 60, defaulting to 20. Reuse `BusMap`, `positionAt` and `ghostAt`. Each `Run` stores a `VisibleFrom` time, returned as `from`, so the demo opens at 08:00 and ends at 10:00.
- [ ] **Step 4:** Run both test commands. Expected: PASS.
- [ ] **Step 5:** Commit `feat: add replay`.

### Task 16: Route pages

**Files:** Create the `DailyRouteSummary` entity and its migration, `src/GhostBus.Web/History/{DailySummaryBuilder,RouteEndpoints}.cs`, `src/ghostbus-ui/src/routes/{RoutePage,ProblemRoutes,DelayChart}.tsx`; Test `tests/GhostBus.Web.Tests/History/DailySummaryTests.cs`, UI tests alongside

| Address | Returns |
|---|---|
| `GET /api/routes/problems?date` | Top 10 routes by possible ghosts plus "no sign of bus", then by lowest on-time share |
| `GET /api/routes/{routeId}/days/{date}` | On-time share, median delay per 15 minutes, ghost list, bunching list |

- [ ] **Step 1: Write the failing tests**
  - On-time share is on-time updates divided by all matched, on-route updates.
  - A route with fewer than 20 such updates shows `Not enough data`, never 0%.
  - `Unclear` trips are counted separately and never as ghosts.
  - The chart has a text table alternative.
- [ ] **Step 2:** Run both test commands. Expected: FAIL.
- [ ] **Step 3:** Implement. Rebuild summaries when a run ends and every 15 minutes during a live run. Load the dataviz skill before writing the chart.
- [ ] **Step 4:** Run both test commands. Expected: PASS.
- [ ] **Step 5:** Commit `feat: add route pages`.

---

## Part 4: Ready to show

### Task 17: Demo recording and one-command start

**Files:** Create `Dockerfile`, `.env.example`, `data/demo/{positions.jsonl.gz,timetable.zip}`, `tests/e2e/demo.spec.ts`, `tests/GhostBus.Web.Tests/DemoRecordingTests.cs`; Modify `docker-compose.yml`, CI

- [ ] **Step 1: Make the recording.** Record 07:30–10:00 on a normal term-time Tuesday, Wednesday or Thursday, from 5 January 2027 onwards, because Christmas timetables are not typical. Trim the timetable to that date. If the terms do not allow sharing, generate the recording from the trimmed timetable, label it `Generated data`, and confirm the timetable itself may be shared.
- [ ] **Step 2: Write the failing tests**
  - `Demo_recording_gives_the_checked_alerts`: compares against `data/demo/expected-alerts.json`, created only after ten alerts have been checked by hand against the positions.
  - Browser test: open `/`, see `Recorded data` and at least 50 buses, confirm one has moved after 10 seconds, open an alert, then play the replay at 60x.
- [ ] **Step 3: Implement.** Build the UI and server into one image. Compose runs it with PostGIS on `http://localhost:8080`. An empty `BODS_API_KEY` starts the demo.
- [ ] **Step 4:** From a fresh clone, run `docker compose up --build`. Expected: buses moving within 2 minutes of the containers starting.
- [ ] **Step 5:** Run `npx playwright test`. Expected: PASS. Add it to CI.
- [ ] **Step 6: Check smoothness.** With 500 generated buses, record a 30-second browser performance trace. Expected: average of at least 50 frames per second. If not, fix it before continuing.
- [ ] **Step 7: Check both processor types.** Build the application image for `linux/amd64` and `linux/arm64` in CI. The database image, `imresamu/postgis`, already supports both; the official one does not.
- [ ] **Step 8:** Commit `feat: add one-command demo`.

### Task 18: README and final check

**Files:** Create `README.md`, `LICENSE` (MIT), `docs/images/replay.gif`, `docs/decisions/*.md`

- [ ] **Step 1:** Record a GIF of the replay at 20x, about 10 seconds long and under 10 MB, with a ghost bus visible.
- [ ] **Step 2: Write the README** in the spec's order (section 12). "Key decisions" explains: one application instead of several services, time passed in as data, saying "unclear", and why recordings run through the live code. Give each its own one-page record in `docs/decisions/` with the context, choice, alternatives and drawbacks, plus one for using two projects instead of four.
- [ ] **Step 3:** Follow the README exactly from a fresh clone and fix anything unclear.
- [ ] **Step 4:** Run `dotnet test`, `npm test -- --run` and `npx playwright test`. Expected: all PASS.
- [ ] **Step 5:** Search the full Git history for the BODS key. Expected: no matches.
- [ ] **Step 6:** Commit `docs: add README`. Publish to GitHub only when the owner asks.
