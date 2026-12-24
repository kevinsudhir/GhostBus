# Live bus map with ghost bus detection: design

Working name: **GhostBus** (availability not checked)
Date: 2026-12-22
Status: approved 2026-12-22

Items marked **[call]** are choices made while writing this document. They were not discussed beforehand, so check these first.

## 1. Why build it

This is a portfolio project to show strong C#/.NET work with immediate visual impact. A visitor should see real buses gliding around a city within seconds, then discover that the system behind it spots buses that never turned up.

It is not being designed as a product to sell.

## 2. Goals and limits

**It succeeds if:**

- One Docker command starts a moving, interesting map, with no key or account needed.
- With a free key, the same application shows live buses.
- Possible ghost buses, late buses and bunched buses are easy to spot and explain.
- A visitor can replay a two-hour rush hour in about six minutes.
- The application says "unclear" when the data does not support an answer.

**Left out:** journey planning, arrival predictions, trains and trams, more than one city at a time, user accounts **[call]**, phone notifications, native mobile app, public hosting.

**It would be a failure if** the map stuttered, the demo depended on an outside service being up, or it accused operators of missing services because of poor data.

## 3. Approaches considered

| Approach | Trade-off | Decision |
|---|---|---|
| A. Browser draws the feed directly | Quick and pretty, but shows almost no .NET work and cannot detect anything over time | Rejected |
| B. One .NET application collects, analyses, stores and streams, with a recording for demos | Shows real backend depth and still runs with one command | **Recommended** |
| C. Several services joined by a message broker | Impressive on a diagram, but one city's data does not need it, and it is harder to run and explain | Rejected |

## 4. What visitors see

**Live map**

```text
LIVE · LEEDS        312 buses · 41 late · 3 possible ghosts
[ Search route ]                              [ Live | Replay ]
------------------------------------------------------------
                                          | ALERTS
   [ full-screen dark map ]               | ◌ Route 49, 08:12
   buses glide along their routes         |   No sign of this bus
                                          | ●● Route 1
   ● on time   ● late   ◌ possible ghost  |   2 buses together
   ●● bunched  · not matched              | ● Route 16, 18 min late
------------------------------------------------------------
Updated 12 seconds ago
```

- **Ghost marker:** a possible ghost appears as a faint, hollow bus gliding where the timetable says it should be. This is the project's signature visual.
- **Click a bus:** its route is drawn, with its next stops, how late it is and its recent trail.
- **Click an alert:** the map moves there and explains why it was raised, in plain words.
- **Search a route:** everything else fades.
- **Search a bus stop:** its next buses in the coming hour, with expected times where a bus can be seen, the timetabled time where it cannot, and a warning where there is no sign of one. Stops often share a name, so each result lists its routes and direction.
- **Filters:** the key also chooses what is shown. A selected bus is never hidden.

**Replay:** the same map with a timeline, play and pause, speeds of 1x, 5x, 20x and 60x, and marks showing when alerts happened. Each visitor controls their own replay.

**Route page:** for one route and day, the share of buses on time, a simple chart of delay through the day, and lists of possible ghosts and bunching. A "routes with most problems" list links here.

**Accessibility:** each status has its own shape as well as colour. Alerts are also a readable list, and visitors who prefer less motion see buses jump rather than glide. Everything on the map can also be reached from the panel with a keyboard: a first link skips the map, every bus is in a list, and the keyboard moves to whatever was opened. The browser test checks the main screens against WCAG 2.2 AA.

## 5. Data

| Data | Source | Use |
|---|---|---|
| Bus positions | Bus Open Data Service (BODS), England, GTFS-RT format | Where each bus is |
| Timetables | BODS, GTFS format | Where each bus should be |
| Background map | OpenFreeMap, drawn with MapLibre | Streets, no key needed |

**Known facts**

- Operators must update positions at least every 30 seconds (government technical guidance).
- About half of raw records can be duplicates (2026 research paper using this feed).
- In a September 2024 test, up to 50% of records in one download had no trip ID, and up to 20% across a day after removing duplicates. Many gaps were at the start or end of routes.

**City:** Leeds, chosen after comparing it with Manchester and Birmingham (see `docs/data-check.md`). The area is a configuration setting, so another city can be used.

**Buses only:** trams and long-distance coaches are left out of the timetable, because they are not in the live bus feed.

**Two ways to run**

- **Demo (default):** a recording of a real weekday, 07:30–10:00, is fed through the same processing as live data. The map is clearly labelled "Recorded data" and loops. The first 30 minutes are warm-up, so the visible demo is 08:00–10:00.
- **Live:** used when a BODS key is supplied.

## 6. First step: check the data

Before building features, collect one hour of Leeds data and that day's timetable, then measure:

| Check | Needed to continue |
|---|---|
| Moving buses that match a timetabled trip | At least 70% |
| Matched trips with a drawn route line | Any share; stops can be joined where a line is missing |
| Time between new positions per bus | Usually 60 seconds or less |
| Timetable download | Available for a region, or small enough to filter from the national file |
| Terms of use | Recorded data may be included in a public repository |

Leeds, Manchester and Birmingham were compared, and Leeds was chosen. If recordings may not be shared, include a script that makes one with the user's own key, plus a small generated recording for the demo and tests.

The project owner registers for the BODS key personally. The key is kept out of the repository.

## 7. From position to status

Limits below are **[call]** and live in configuration.

**Collecting:** ask for new data every 20 seconds. Skip records already seen for the same bus and timestamp, and those outside the city. Reject timestamps over 5 minutes old or more than 1 minute in the future, and jumps that would need over 120 km/h.

**Matching:** use the trip ID when it exists in that day's timetable. If the ID disappears, keep the bus on its last trip for up to 5 minutes, unless it has reached the last stop. Otherwise the bus is *not matched*: shown in grey and never called late.

**Progress:** place the bus at the nearest point on its route line. On routes that pass the same place twice, choose the point that best continues from its last position. A bus more than 200 m from the line is *off route*, and its delay is not calculated.

**Delay:** compare the actual time with the timetable at that point, estimating between stops. A bus waiting at its first stop before departure is on time. A bus over 60 minutes late or 30 minutes early is probably reporting the wrong trip, so it is *not matched*. (Added after a real recording showed one bus "121 minutes late" and another "71 minutes early".) A bus that drives off again after finishing its trip, or is still at its first stop 15 minutes after it was due to leave, is also *not matched* until its trip changes or it sets off. (Added after the rush-hour recording showed trackers that kept naming a finished trip, and one that never moved.)

| Status | Meaning |
|---|---|
| Early | More than 1 minute early |
| On time | Up to 1 minute early or 5 minutes late |
| Late | More than 5 and up to 15 minutes late |
| Very late | More than 15 minutes late |

**Bunching:** two buses on the same route and direction, timetabled at least 5 minutes apart, stay within 300 m of each other for 2 minutes. The first and last 500 m of a route are ignored, because buses queue there.

**Silent buses:** fade after 2 minutes without an update and leave the map after 5.

## 8. Possible ghost buses

Only trips that start inside the city are checked, and only if data was being collected for the full 15 minutes before they were due. This stops false alerts when the application or a recording has just started.

1. Ten minutes after a trip should have started, look for any matched bus on it, from 15 minutes before its start time.
2. If there is one, there is no alert.
3. If an unmatched bus has recently followed the same route line, mark the trip *unclear*. "Followed" means at least 3 positions within 50 m of the line, covering 500 m in the right direction, since 15 minutes before the start time.
4. Otherwise show a *possible ghost*.

| Later event | Result |
|---|---|
| A matched bus appears | Alert closes as *started late* |
| An unmatched bus follows the route | Alert changes to *unclear* |
| The trip's scheduled end passes with no bus | Recorded as *no sign of bus* |
| The operator's checks are paused | Alert changes to *unclear* |

**Protection against false alarms:** ghost checks pause for everyone if no new data arrives for 2 minutes. They pause for one operator if fewer than half its trips due in the last 30 minutes have a matched bus, because that suggests a data problem. If an operator had fewer than 4 trips due in that time, all its trips so far that day are used instead, and checks stay paused until at least one has had a matched bus. The screen says when checks are paused. After a pause, trips that were due during it are marked *unclear*.

The wording is always "possible ghost" or "no sign of bus", never "cancelled".

## 9. Smooth movement

Positions arrive in steps, so the browser shows buses about 60 seconds behind and moves them steadily between the last two known points. Matched buses follow the route line instead of cutting across buildings. If an update is late, a bus stops at its last known point; it is never moved on a guess. (30 seconds was planned, but in a real recording 35% of movement had not arrived by then. After 60 seconds only 0.4% was missing.)

Target: 500 moving buses at 50 or more frames per second on an ordinary laptop.

## 10. Technical design

| Part | Choice |
|---|---|
| Backend | ASP.NET Core on .NET 10 (LTS), one application split into modules |
| Database | PostgreSQL with PostGIS (map queries), using EF Core |
| Live updates | SignalR, sending only what changed |
| Frontend | React and TypeScript with MapLibre |
| Running it | Docker Compose |
| Automated checks | GitHub Actions |

```text
BODS feed ---+
             +--> Collect --> Match --> Detect --> SignalR --> React map
Recording ---+                  ^          |
                                |          +--> PostgreSQL --> Replay, route pages
Timetable import ---------------+
```

**Modules:** *Timetables*, *Collection*, *Tracking* (matching, progress and delay), *Detection* (ghosts and bunching), *Streaming* and *History*. The rules in sections 7 and 8 are plain C# classes that receive the current time as an input, so a recording gives the same result at any speed.

**Main records:** TimetableVersion, Route, Trip, TripStop, Stop, RouteLine, Run, BusPosition, TripStatus, Alert, DailyRouteSummary. A *Run* is one day of live data or one pass of a recording, which keeps demo data separate from real data.

**Demo start-up:** the recording is processed once at full speed to fill Replay and the route pages. It then plays at normal speed as the "live" feed. That looping run is cleared each time it restarts.

**Timetable updates:** imported once a night. The new version replaces the old one only after a complete import; if it fails, yesterday's stays in use and a warning is logged. The new timetable takes effect at 04:00, when each service day begins.

**Time:** stored in UTC and shown in UK time. Timetables may list times such as 25:10 for services after midnight, and clock changes must be handled.

**Storage:** detailed positions are kept for 7 days and daily summaries indefinitely.

**After a restart:** current trips and open alerts are reloaded, so alerts are not duplicated.

**If something is unavailable:** a failed feed is retried with increasing waits, and so is a failed timetable download, and the screen shows the age of the data. If background map tiles fail to load, buses and routes still appear on a plain background.

## 11. Tests

- **Rule tests** for matching, progress, delay, bunching and every ghost outcome.
- **Database tests** against real PostgreSQL with PostGIS in a container.
- **Recording test:** a short, checked recording must always produce the same alerts.
- **One browser test:** the demo opens, buses move, and an alert can be opened.

The tests worth pointing to in an interview:

1. A recording gives identical alerts at 1x and 60x.
2. A feed outage creates no ghost alerts.
3. A service running after midnight, or on a clock-change night, is matched to the right day.
4. The same position received twice counts once.
5. A bus on a route that crosses itself does not jump to the wrong part of the line.

## 12. README

In this order: replay GIF, one-sentence summary, how to run it, what to look for, architecture diagram, how ghost detection works, key decisions and trade-offs, how to run the tests, data credits, known limits.

Credits must cover BODS, OpenStreetMap, OpenMapTiles and OpenFreeMap.

## 13. Known limits

- A possible ghost may be a bus with a broken tracker. No public source was confirmed that would settle this.
- Unmatched buses reduce accuracy, especially near the ends of routes.
- The background map needs an internet connection.
- There is no sign-in, so the project does not show authentication work. **[call]**

## 14. Left to the builder

Folder layout, libraries, exact visual styling, API routes, and database indexes, provided the rules above hold.
