import type { Fix, GhostPath, Line } from '../shared/types';

export type Place = { lat: number; lon: number; bearing: number | null };

/** Finds a line that has already loaded. */
export type LineLookup = (id: string) => Line | undefined;

const DEGREES = 180 / Math.PI;

/** The point a distance along a line, and the direction of travel there. */
export function pointAlong(line: Line, metres: number): { lat: number; lon: number; bearing: number } {
  const end = Math.max(
    1,
    firstIndexAfter(line.metres, metres, (value) => value),
  );
  const last = Math.min(end, line.points.length - 1);
  const from = line.points[last - 1]!;
  const to = line.points[last]!;
  const share = shareBetween(line.metres[last - 1]!, line.metres[last]!, metres);
  return {
    lon: mix(from[0], to[0], share),
    lat: mix(from[1], to[1], share),
    bearing: bearingBetween({ lon: from[0], lat: from[1] }, { lon: to[0], lat: to[1] }),
  };
}

/**
 * Where to draw a bus at a moment. It moves steadily between known positions, following its route when
 * both are on the same line, and is never moved past the last one.
 */
export function positionAt(fixes: readonly Fix[], time: number, lineOf: LineLookup): Place | null {
  const next = firstIndexAfter(fixes, time, (fix) => fix.at);
  const from = fixes[Math.max(0, next - 1)];
  const to = fixes[Math.min(next, fixes.length - 1)];
  if (!from || !to) {
    return null;
  }

  const share = shareBetween(from.at, to.at, time);
  if (from.along !== null && to.along !== null && from.lineId !== null && from.lineId === to.lineId) {
    const line = lineOf(from.lineId);
    if (line) {
      return pointAlong(line, mix(from.along, to.along, share));
    }
  }

  const start = placeOf(from, lineOf);
  const end = placeOf(to, lineOf);
  const hasMoved = start.lat !== end.lat || start.lon !== end.lon;
  return {
    lat: mix(start.lat, end.lat, share),
    lon: mix(start.lon, end.lon, share),
    bearing: hasMoved ? bearingBetween(start, end) : end.bearing,
  };
}

/** Where a missing bus should be at a moment, or null when it should not be running. */
export function ghostAt(ghost: GhostPath, time: number, line: Line): { lat: number; lon: number } | null {
  const first = ghost.schedule[0];
  const last = ghost.schedule.at(-1);
  if (!first || !last || time < first[0] || time > last[0]) {
    return null;
  }

  const next = firstIndexAfter(ghost.schedule, time, ([due]) => due);
  const from = ghost.schedule[next - 1]!;
  const to = ghost.schedule[next] ?? last;
  return pointAlong(line, mix(from[1], to[1], shareBetween(from[0], to[0], time)));
}

/** Uses the point on the line when there is one, so a bus does not hop sideways when it leaves its route. */
function placeOf(fix: Fix, lineOf: LineLookup): Place {
  const line = fix.lineId !== null && fix.along !== null ? lineOf(fix.lineId) : undefined;
  return line ? pointAlong(line, fix.along!) : { lat: fix.lat, lon: fix.lon, bearing: null };
}

function firstIndexAfter<T>(items: readonly T[], target: number, valueOf: (item: T) => number): number {
  let low = 0;
  let high = items.length;
  while (low < high) {
    const middle = (low + high) >>> 1;
    if (valueOf(items[middle]!) > target) {
      high = middle;
    } else {
      low = middle + 1;
    }
  }
  return low;
}

function shareBetween(from: number, to: number, value: number): number {
  return to <= from ? 1 : Math.min(1, Math.max(0, (value - from) / (to - from)));
}

function mix(from: number, to: number, share: number): number {
  return from + (to - from) * share;
}

/** Accurate enough over the short distances between points in a city. */
function bearingBetween(from: { lat: number; lon: number }, to: { lat: number; lon: number }): number {
  const east = (to.lon - from.lon) * Math.cos(from.lat / DEGREES);
  return (Math.atan2(east, to.lat - from.lat) * DEGREES + 360) % 360;
}
