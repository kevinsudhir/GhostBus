import type { Feature, FeatureCollection, Point } from 'geojson';
import type { TrackedBus } from '../live/liveState';
import type { Shown } from '../shared/filter';
import type { Alert, BusStatus, Selection, TrailPoint } from '../shared/types';
import { ghostAt, positionAt, type LineLookup } from './motion';

const FADE_AFTER_SECONDS = 120;
const FADE_FOR_SECONDS = 30;
const SILENT_OPACITY = 0.3;
const OTHER_ROUTE_OPACITY = 0.12;

export type MapBus = Pick<TrackedBus, 'id' | 'route' | 'lineId' | 'status' | 'at' | 'fixes'>;

/** Everything to draw at one moment. `time` is the moment drawn, which is behind `now` on the live map. */
export type Frame = { time: number; now: number; buses: Iterable<MapBus>; alerts: Iterable<Alert> };

/** What stands out. Null means nothing is chosen. */
export type Emphasis = {
  route: string | null;
  selection: Selection | null;
  /** What the filters leave out. Something that is selected is always drawn. */
  hidden: ReadonlySet<Shown>;
};

export type BusProperties = {
  id: string;
  status: BusStatus;
  bearing: number | null;
  opacity: number;
  selected: boolean;
};
export type GhostProperties = { id: string; opacity: number; selected: boolean };

type LonLat = [lon: number, lat: number];

export function busFeatures(
  { time, now, buses, alerts }: Frame,
  { route, selection, hidden }: Emphasis,
  lineOf: LineLookup,
): FeatureCollection<Point, BusProperties> {
  const selected = selectedBuses(selection, alerts);
  const features: Feature<Point, BusProperties>[] = [];
  for (const { id, status, at, fixes, route: busRoute } of buses) {
    const place = hidden.has(status) && !selected.has(id) ? null : positionAt(fixes, time, lineOf);
    if (place) {
      const opacity = route !== null && busRoute !== route ? OTHER_ROUTE_OPACITY : opacityAfter(now - at);
      features.push(pointFeature(place, { id, status, bearing: place.bearing, opacity, selected: selected.has(id) }));
    }
  }
  return { type: 'FeatureCollection', features };
}

/** Buses that should be running but have not been seen, gliding where the timetable says they should be. */
export function ghostFeatures(
  { time, alerts }: Frame,
  { route, selection, hidden }: Emphasis,
  lineOf: LineLookup,
): FeatureCollection<Point, GhostProperties> {
  const features: Feature<Point, GhostProperties>[] = [];
  for (const alert of alerts) {
    const selected = selection?.kind === 'alert' && selection.id === alert.id;
    const place = hidden.has('possibleGhost') && !selected ? null : ghostPlace(alert, time, lineOf);
    if (place) {
      const opacity = route !== null && alert.route !== route ? OTHER_ROUTE_OPACITY : 1;
      features.push(pointFeature(place, { id: alert.id, opacity, selected }));
    }
  }
  return { type: 'FeatureCollection', features };
}

/** Where the selected thing is drawn, or null when it is no longer there. */
export function locate(
  selection: Selection,
  { time, buses, alerts }: Frame,
  lineOf: LineLookup,
): { lat: number; lon: number } | null {
  const placeOf = (id: string | undefined) => {
    const bus = find(buses, id);
    return bus ? positionAt(bus.fixes, time, lineOf) : null;
  };
  if (selection.kind === 'bus') {
    return placeOf(selection.id);
  }

  const alert = find(alerts, selection.id);
  return alert ? (ghostPlace(alert, time, lineOf) ?? placeOf(alert.busIds[0]) ?? alert) : null;
}

/** The routes to draw: those of the selection, or else every version of the chosen route. */
export function highlightedLines({ buses, alerts }: Frame, { route, selection }: Omit<Emphasis, 'hidden'>): string[] {
  const lines = new Set<string | null | undefined>();
  if (selection) {
    const ids = selectedBuses(selection, alerts);
    for (const bus of buses) {
      if (ids.has(bus.id)) {
        lines.add(bus.lineId);
      }
    }
    if (selection.kind === 'alert') {
      lines.add(find(alerts, selection.id)?.ghost?.lineId);
    }
  } else if (route !== null) {
    for (const bus of buses) {
      if (bus.route === route) {
        lines.add(bus.lineId);
      }
    }
  }
  return [...lines].filter((id) => id !== null && id !== undefined);
}

/** The path a bus has taken, ending where it is drawn rather than where it has since moved to. */
export function trailCoordinates(
  trail: readonly TrailPoint[],
  bus: MapBus,
  time: number,
  lineOf: LineLookup,
): LonLat[] {
  const place = positionAt(bus.fixes, time, lineOf);
  const passed = trail.filter(([, , at]) => at <= time).map(([lon, lat]): LonLat => [lon, lat]);
  return place ? [...passed, [place.lon, place.lat]] : passed;
}

type ScreenPoint = { x: number; y: number };

export function nearest<T>(items: readonly T[], to: ScreenPoint, placeOf: (item: T) => ScreenPoint): T | undefined {
  const distance = (item: T) => Math.hypot(placeOf(item).x - to.x, placeOf(item).y - to.y);
  return items.toSorted((first, second) => distance(first) - distance(second))[0];
}

function selectedBuses(selection: Selection | null, alerts: Iterable<Alert>): ReadonlySet<string> {
  if (!selection) {
    return new Set();
  }
  return new Set(selection.kind === 'bus' ? [selection.id] : find(alerts, selection.id)?.busIds);
}

function ghostPlace({ ghost }: Alert, time: number, lineOf: LineLookup) {
  const line = ghost ? lineOf(ghost.lineId) : undefined;
  return ghost && line ? ghostAt(ghost, time, line) : null;
}

function find<T extends { id: string }>(items: Iterable<T>, id: string | undefined): T | undefined {
  for (const item of items) {
    if (item.id === id) {
      return item;
    }
  }
  return undefined;
}

function opacityAfter(silentSeconds: number): number {
  const faded = Math.min(1, Math.max(0, (silentSeconds - FADE_AFTER_SECONDS) / FADE_FOR_SECONDS));
  return 1 - faded * (1 - SILENT_OPACITY);
}

export function pointFeature<T>({ lat, lon }: { lat: number; lon: number }, properties: T): Feature<Point, T> {
  return { type: 'Feature', geometry: { type: 'Point', coordinates: [lon, lat] }, properties };
}
