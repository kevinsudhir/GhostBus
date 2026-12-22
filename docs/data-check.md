# Data check: is the live data good enough?

**Decision: build for Leeds.** Checked on Tuesday 22 December 2026, 16:37–17:07 UK time, during the evening rush hour.

## Results

| Measurement | Needed | Leeds | Manchester | Birmingham |
|---|---|---|---|---|
| Moving buses matched to the timetable | 70% | **98.1%** | 96.3% | 95.9% |
| Due trips that had a bus | – | **95.6%** of 91 | 95.5% of 201 | 39.7% of 478 |
| Trips with a drawn route line | – | 82.8% | **1.9%** | 94.0% |
| Median time between positions | 60 s | 27 s | 21 s | 20 s |
| Vehicle IDs in two places at once | under 1% | 0% | 0% | 0% |
| Buses on the map | – | 422 | 936 | 890 |
| Trimmed timetable for the city | – | 11.6 MB | 7.9 MB | 26.9 MB |
| Failed requests (of 91) | – | 0 | 0 | 0 |

## Why Leeds

- **Manchester** matches well, but almost no trips have a drawn route line. Buses would appear to cut through buildings.
- **Birmingham** lists its largest operator twice, under two operator names. The live data only uses one, so 181 trips in 20 minutes looked as if they had no bus.
- **Leeds** has the best matching, drawn lines for most trips, and fewer buses to process and draw.

## What the check changed

Timetables also contain trams and long-distance coaches. They are not in the live bus feed, so every one would have been reported as a possible ghost bus. They are now left out when the timetable is read.

## How the data is accessed

| Item | Detail |
|---|---|
| Live positions | `https://data.bus-data.dft.gov.uk/api/v1/gtfsrtdatafeed/`, GTFS Realtime format, refreshed every 10 seconds |
| Area filter | `boundingBox=minLongitude,minLatitude,maxLongitude,maxLatitude` |
| Key | `api_key` in the address. It must be kept out of logs |
| Timetables | `https://data.bus-data.dft.gov.uk/timetable/download/gtfs-file/{region}/`, no key needed, refreshed daily around 06:00 GMT |
| Leeds region | `yorkshire` (235 MB, about 3 minutes to download, 10 seconds to trim) |
| Request limits | None stated in the developer guide |
| Reuse | The guide says "You do not need a license to use the data". The site is published under the [Open Government Licence v3.0](https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/), which allows sharing with credit |

The service also offers disruptions data, which has not been examined. It might help confirm that a trip was cancelled.

## Limits of this check

- It covers one 30-minute period, three days before Christmas.
- "Due trips" covers trips that started in the city during the first 20 minutes, so each had 10 minutes to appear.

## Repeat it

Set `BODS_API_KEY`, then run:

```shell
dotnet run --project tools/GhostBus.DataCheck -- record --cities leeds --minutes 30 --out data/raw
dotnet run --project tools/GhostBus.DataCheck -- timetable --city leeds --out data/raw/leeds-region.zip
dotnet run --project tools/GhostBus.DataCheck -- trim --city leeds --gtfs data/raw/leeds-region.zip --date 2026-12-22 --out data/raw/leeds-city.zip
dotnet run --project tools/GhostBus.DataCheck -- check --city leeds --recording data/raw/leeds.recording.jsonl.gz --gtfs data/raw/leeds-city.zip
```
