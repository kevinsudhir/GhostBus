# GhostBus

[![CI](https://github.com/kevinsudhir/GhostBus/actions/workflows/ci.yml/badge.svg)](https://github.com/kevinsudhir/GhostBus/actions/workflows/ci.yml)

![Buses moving through Leeds in the replay. A filter then leaves only the late buses and a possible ghost bus, shown as a white ring](docs/images/replay.gif)

**A live map of every bus in Leeds that finds the "ghost buses": the ones on the timetable that never turned up.**

.NET 10 · ASP.NET Core · SignalR · EF Core · PostgreSQL with PostGIS · React · TypeScript · MapLibre · Docker

## Run it

You need [Docker](https://www.docker.com/products/docker-desktop/). You do not need a key or an account.

```shell
docker compose up --build
```

Open <http://localhost:8080>. The first build takes a few minutes. After that, buses appear in a minute or two, played from a recording of real buses.

**To see live buses instead**, get a free key from the [Bus Open Data Service](https://data.bus-data.dft.gov.uk/), copy `.env.example` to `.env`, put the key in it, and run the command again. The first live start also downloads the timetable for Yorkshire (235 MB).

## What to look for

- **Now:** buses follow their real routes and turn corners. Each status has its own shape as well as its own colour. Choose an alert to see why it was raised.
- **White rings are possible ghosts.** They glide where the timetable says a bus should be.
- **Bus stops:** search for a stop, such as Corn Exchange, to see its next buses, how late they are, and any with no sign of a bus.
- **Filters:** choose what the map shows, or leave only the late and missing buses.
- **Replay:** the same map at up to 60 times the speed. The marks on the timeline show when alerts happened.
- **Routes:** which routes had the most problems, and how late they ran through the day.

## How it works

```mermaid
flowchart LR
    feed[Bus Open Data Service] --> collect
    recording[Recording] --> collect
    timetable[Timetable] --> track

    subgraph web [GhostBus.Web]
        collect[Collect<br/>every 20 seconds]
        db[(PostgreSQL<br/>+ PostGIS)]
        live[Live picture]
        history[Replay and<br/>route pages]
    end

    subgraph core [GhostBus.Core: rules only]
        track[Match to trip] --> delay[Work out delay] --> detect[Find ghosts, bunching<br/>and very late buses]
    end

    collect --> track
    detect --> db --> history
    detect --> live
    live -- SignalR, changes only --> map[React map]
    history -- HTTP --> map
```

| Folder | What it holds |
|---|---|
| [`src/GhostBus.Core`](src/GhostBus.Core) | The rules. No database, web, network or clock |
| [`src/GhostBus.Web`](src/GhostBus.Web) | Collecting, storing, the API and live updates |
| [`src/ghostbus-ui`](src/ghostbus-ui) | The map, replay and route pages |
| [`tests`](tests) | Rule tests, tests with a real database, and a browser test |
| [`tools/GhostBus.DataCheck`](tools/GhostBus.DataCheck) | Makes recordings and measures data quality |

## How a ghost bus is found

A missing bus and a broken tracker look the same in the data, so the rules look for every other explanation first.

1. **Ten minutes after a trip should have started,** look for a bus that has reported it.
2. **If there is none, check whether the data can be trusted.** Was there a gap? Is most of this operator's fleet missing? If so, the trip is *unclear*.
3. **Look for a bus that hides which trip it is on.** If one has just followed the same route, the trip is *unclear*.
4. **Otherwise, it is a *possible ghost*.** If a bus turns up later, that becomes *started late*. If none does, it ends as *no sign of this bus*.

It never says "cancelled", because the data cannot show that. The code is in [`GhostDetector.cs`](src/GhostBus.Core/Detection/GhostDetector.cs).

## Key decisions

| Decision | In short |
|---|---|
| [One application instead of several services](docs/decisions/001-one-application.md) | One stream of data, where every step needs the one before |
| [Time is passed in as data](docs/decisions/002-time-is-data.md) | A recording gives the same alerts at 1x and 60x |
| [Saying "unclear" instead of guessing](docs/decisions/003-saying-unclear.md) | Missing a ghost is better than accusing an operator wrongly |
| [Recordings go through the live code](docs/decisions/004-recordings-use-the-live-code.md) | The demo shows what the code does today |
| [Two projects instead of four](docs/decisions/005-two-projects.md) | Rules in one, the outside world in the other |
| [Buses are drawn a minute behind](docs/decisions/006-drawn-a-minute-behind.md) | Measured: 0.4% of movement is missing, instead of 35% at 30 seconds |
| [PostgreSQL instead of SQL Server](docs/decisions/007-postgresql.md) | Small enough for a laptop, and runs on ARM computers |
| [A public demo without a server](docs/decisions/008-a-demo-without-a-server.md) | Free, always quick, and checked against what the code does |

## Tests

| What | Command | Needs |
|---|---|---|
| Rules, database and API | `dotnet test` | .NET 10 SDK, Docker |
| UI | `npm ci`, then `npm test -- --run` in `src/ghostbus-ui` | Node.js 24 or newer |
| Whole demo in a browser | `npm ci`, then `npx playwright install chromium`, then `npx playwright test` in `tests/e2e` | The demo running |

Five worth reading:

- [A recording gives identical alerts at 1x and 60x](tests/GhostBus.Web.Tests/Running/RunProcessorTests.cs)
- [A gap in the data creates no ghosts](tests/GhostBus.Core.Tests/Detection/GhostDetectorTests.cs)
- [A bus running after midnight, or on a night the clocks change, belongs to the right day](tests/GhostBus.Core.Tests/Timetables/ServiceTimeTests.cs)
- [Restarting halfway gives the same result as never stopping](tests/GhostBus.Web.Tests/Running/RunProcessorTests.cs)
- [Every alert in the demo recording](tests/GhostBus.Web.Tests/DemoRecordingTests.cs)

## Working on it

Run only the database in Docker, which needs the least memory:

```shell
docker compose up --detach --wait database
dotnet run --project src/GhostBus.Web
```

Then, in another terminal, run `npm ci` and `npm run dev` in `src/ghostbus-ui`, and open <http://localhost:5173>. The API is described at `/openapi/v1.json`.

To put the recorded demo online for others to try, with or without a server, see [hosting](docs/hosting.md).

## Data credits

- Bus positions and timetables: [Bus Open Data Service](https://www.bus-data.dft.gov.uk/), Department for Transport. Contains public sector information licensed under the [Open Government Licence v3.0](https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/). The timetable has been cut down to one city and a few days.
- Street map: [OpenFreeMap](https://openfreemap.org), [© OpenMapTiles](https://www.openmaptiles.org/), data from [OpenStreetMap](https://www.openstreetmap.org/copyright).

The code is available under the [MIT licence](LICENSE).

## Known limits

- A possible ghost may be a bus with a broken tracker. No public source was found that could settle it.
- Some buses do not say which trip they are on, mostly near the ends of routes. That makes some trips unclear.
- The street map needs an internet connection. Without it, buses appear on a plain background.
- Only one copy of the application can run at a time ([why](docs/decisions/001-one-application.md)).
- There is no sign-in, because everything shown is public.
