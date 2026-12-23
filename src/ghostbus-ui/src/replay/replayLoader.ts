import type { MapBus } from '../map/features';
import type { BusStatus, Fix, ReplayRun, ReplaySeries } from '../shared/types';

const PART_SECONDS = 300;
const LOOK_AHEAD_SECONDS = 60; // A bus is drawn on its way to its next position, so that must have arrived too.
const SILENT_SECONDS = 300;
const RETRY_MS = 1_000;
const KEEP_PARTS = 8;

type ReplayFix = Fix & { route: string | null; status: BusStatus };
type Journeys = ReadonlyMap<string, readonly ReplayFix[]>;
type Part = { series?: readonly ReplaySeries[]; request: AbortController };

/** Loads a replay in five-minute parts, a little before each is needed. */
export function createReplayLoader(
  runId: string,
  { from, to }: Pick<ReplayRun, 'from' | 'to'>,
  load: (address: string, options: RequestInit) => Promise<Response> = (address, options) => fetch(address, options),
) {
  const parts = new Map<number, Part>();
  const lastPart = Math.max(0, Math.ceil((to - from) / PART_SECONDS) - 1);
  let joined: { key: string; journeys: Journeys } | undefined;

  const partAt = (time: number) => Math.min(lastPart, Math.max(0, Math.floor((time - from) / PART_SECONDS)));

  async function fetchPart(index: number) {
    const part: Part = { request: new AbortController() };
    parts.set(index, part);
    const start = from + index * PART_SECONDS;
    const query = new URLSearchParams({ from: `${start}`, to: `${Math.min(to, start + PART_SECONDS)}` });
    try {
      const response = await load(`/api/replay/${runId}/positions?${query}`, { signal: part.request.signal });
      if (!response.ok) {
        throw new Error(`Part of the replay could not be loaded: ${response.status}`);
      }
      part.series = (await response.json()) as ReplaySeries[];
    } catch {
      if (!part.request.signal.aborted) {
        setTimeout(() => parts.get(index) === part && parts.delete(index), RETRY_MS);
      }
    }
  }

  function forget(wanted: readonly number[]) {
    for (const [index, part] of parts) {
      const isUnwanted = !wanted.includes(index);
      if (isUnwanted && (!part.series || parts.size > KEEP_PARTS)) {
        part.request.abort();
        parts.delete(index);
      }
    }
  }

  function journeysFrom(index: number): Journeys {
    const [current, next] = [parts.get(index)?.series, parts.get(index + 1)?.series];
    const key = `${index} ${current !== undefined} ${next !== undefined}`;
    if (joined?.key !== key) {
      joined = { key, journeys: join([...(current ?? []), ...(next ?? [])]) };
    }
    return joined.journeys;
  }

  return {
    /** Call often. Asks for the parts around a time, and drops requests that are no longer needed. */
    prepare(time: number) {
      const index = partAt(time);
      const wanted = [index, index + 1].filter((part) => part <= lastPart);
      forget(wanted);
      for (const part of wanted) {
        if (!parts.has(part)) {
          void fetchPart(part);
        }
      }
    },

    isReady: (time: number) =>
      [partAt(time), partAt(time + LOOK_AHEAD_SECONDS)].every((part) => parts.get(part)?.series !== undefined),

    /** The buses on the map at a time, each with its route and status then. */
    busesAt(time: number): MapBus[] {
      const buses: MapBus[] = [];
      for (const [id, fixes] of journeysFrom(partAt(time))) {
        const latest = fixes.findLast((fix) => fix.at <= time);
        if (latest && time - latest.at <= SILENT_SECONDS) {
          const { route, lineId, status, at } = latest;
          buses.push({ id, route, lineId, status, at, fixes });
        }
      }
      return buses;
    },
  };
}

export type ReplayLoader = ReturnType<typeof createReplayLoader>;

function join(all: readonly ReplaySeries[]): Journeys {
  const journeys = new Map<string, ReplayFix[]>();
  for (const { id, route, lineId, points } of all) {
    const fixes = journeys.get(id) ?? [];
    journeys.set(id, fixes);
    for (const [at, lat, lon, along, status] of points) {
      // Each part starts with the last position of the one before.
      if (at > (fixes.at(-1)?.at ?? -Infinity)) {
        fixes.push({ at, lat, lon, along, status, route, lineId });
      }
    }
  }
  return journeys;
}
