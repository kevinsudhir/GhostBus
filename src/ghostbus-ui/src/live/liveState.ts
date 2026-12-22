import type { Alert, Bounds, Bus, Fix, LiveSnapshot, LiveUpdate } from '../shared/types';

/** Buses are drawn a minute behind, so older positions than this are never needed. */
const KEEP_FIXES_SECONDS = 120;

export type TrackedBus = Bus & { fixes: readonly Fix[] };

/** The city as the server last described it. */
export type LiveState = {
  seq: number;
  at: number;
  mode: LiveSnapshot['mode'];
  city: string;
  bounds: Bounds;
  buses: ReadonlyMap<string, TrackedBus>;
  alerts: ReadonlyMap<string, Alert>;
  notice: string | null;
};

export function fromSnapshot(snapshot: LiveSnapshot): LiveState {
  const { seq, at, mode, city, bounds, notice } = snapshot;
  return {
    seq,
    at,
    mode,
    city,
    bounds,
    notice,
    buses: new Map(snapshot.buses.map((bus) => [bus.id, { ...bus, fixes: snapshot.recent[bus.id] ?? [bus] }])),
    alerts: new Map(snapshot.alerts.map((alert) => [alert.id, alert])),
  };
}

/** Returns "resync" when an update was missed, so the whole picture is needed again. */
export function applyUpdate(state: LiveState, update: LiveUpdate): LiveState | 'resync' {
  if (update.seq <= state.seq) {
    return state;
  }
  if (update.seq > state.seq + 1) {
    return 'resync';
  }

  const buses = new Map(state.buses);
  for (const bus of update.buses) {
    buses.set(bus.id, { ...bus, fixes: addFix(buses.get(bus.id)?.fixes ?? [], bus, update.at) });
  }
  for (const id of update.removed) {
    buses.delete(id);
  }

  const alerts = new Map(state.alerts);
  for (const alert of update.alerts) {
    if (alert.closedAt === null) {
      alerts.set(alert.id, alert);
    } else {
      alerts.delete(alert.id);
    }
  }

  return { ...state, seq: update.seq, at: update.at, notice: update.notice, buses, alerts };
}

function addFix(fixes: readonly Fix[], { at, lat, lon, along, lineId }: Fix, now: number): Fix[] {
  const all = [...fixes, { at, lat, lon, along, lineId }];
  const firstNeeded = all.findIndex((fix) => fix.at >= now - KEEP_FIXES_SECONDS);
  // The one before is still needed: the bus may be on its way from there.
  return all.slice(Math.max(0, (firstNeeded === -1 ? all.length : firstNeeded) - 1));
}
