import type { Feature, FeatureCollection, Point } from 'geojson';
import type { TrackedBus } from '../live/liveState';
import type { Alert, BusStatus } from '../shared/types';
import { ghostAt, positionAt, type LineLookup } from './motion';

/**
 * How far behind the server's time buses are drawn. In a recording of Leeds, 35% of movement had not yet
 * arrived 30 seconds later, but only 0.4% had not arrived after 60. Less than this makes buses stop and start.
 */
export const DRAWN_BEHIND_SECONDS = 60;

const FADE_AFTER_SECONDS = 120;
const FADE_FOR_SECONDS = 30;
const FADED_OPACITY = 0.3;

export type BusProperties = { id: string; status: BusStatus; opacity: number; bearing: number | null };
export type GhostProperties = { id: string };

export function busFeatures(
  buses: Iterable<TrackedBus>,
  serverTime: number,
  lineOf: LineLookup,
): FeatureCollection<Point, BusProperties> {
  const features: Feature<Point, BusProperties>[] = [];
  for (const bus of buses) {
    const place = positionAt(bus.fixes, serverTime - DRAWN_BEHIND_SECONDS, lineOf);
    if (place) {
      const { id, status } = bus;
      features.push(
        pointFeature(place, { id, status, bearing: place.bearing, opacity: opacityAfter(serverTime - bus.at) }),
      );
    }
  }
  return { type: 'FeatureCollection', features };
}

/** Buses that should be running but have not been seen, gliding where the timetable says they should be. */
export function ghostFeatures(
  alerts: Iterable<Alert>,
  serverTime: number,
  lineOf: LineLookup,
): FeatureCollection<Point, GhostProperties> {
  const features: Feature<Point, GhostProperties>[] = [];
  for (const { id, ghost } of alerts) {
    const line = ghost && lineOf(ghost.lineId);
    const place = line && ghostAt(ghost, serverTime - DRAWN_BEHIND_SECONDS, line);
    if (place) {
      features.push(pointFeature(place, { id }));
    }
  }
  return { type: 'FeatureCollection', features };
}

function opacityAfter(silentSeconds: number): number {
  const faded = Math.min(1, Math.max(0, (silentSeconds - FADE_AFTER_SECONDS) / FADE_FOR_SECONDS));
  return 1 - faded * (1 - FADED_OPACITY);
}

function pointFeature<T>({ lat, lon }: { lat: number; lon: number }, properties: T): Feature<Point, T> {
  return { type: 'Feature', geometry: { type: 'Point', coordinates: [lon, lat] }, properties };
}
