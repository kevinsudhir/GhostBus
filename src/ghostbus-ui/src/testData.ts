import type { TrackedBus } from './live/liveState';
import { fromSnapshot, type LiveState } from './live/liveState';
import type { LiveStore, LiveView } from './live/liveStore';
import type { Alert, Bus, Departure, LiveSnapshot, Stop } from './shared/types';

/** Examples for tests. 08:20 UK time on 23 December 2026. */
export const NOW = Date.UTC(2026, 11, 23, 8, 20) / 1000;

export function aBus(changes: Partial<Bus> = {}): TrackedBus {
  const bus: Bus = {
    id: 'bus1',
    at: NOW - 10,
    lat: 53.8,
    lon: -1.55,
    along: 0,
    lineId: 'north',
    bearing: null,
    routeId: 'r49',
    route: '49',
    status: 'onTime',
    delaySec: 0,
    ...changes,
  };
  return { ...bus, fixes: [bus] };
}

export function anAlert(changes: Partial<Alert> = {}): Alert {
  return {
    id: 'late:1',
    kind: 'veryLate',
    routeId: 'r16',
    route: '16',
    message: '18 min late',
    lat: 53.81,
    lon: -1.56,
    raisedAt: NOW - 60,
    closedAt: null,
    outcome: 'open',
    busIds: ['bus1'],
    ghost: null,
    ...changes,
  };
}

export function aGhost(changes: Partial<Alert> = {}): Alert {
  const start = NOW - 8 * 60; // 08:12
  return anAlert({
    id: 'ghost:1',
    kind: 'possibleGhost',
    routeId: 'r49',
    route: '49',
    message: 'No sign of this bus',
    busIds: [],
    ghost: {
      lineId: 'north',
      schedule: [
        [start, 0],
        [start + 1200, 1000],
      ],
    },
    ...changes,
  });
}

export function aStop(changes: Partial<Stop> = {}): Stop {
  return {
    id: 's1',
    name: 'Corn Exchange',
    lat: 53.796,
    lon: -1.54,
    routes: ['49', 'X6'],
    towards: 'Bramley',
    ...changes,
  };
}

/** Due at 08:25. */
export function aDeparture(changes: Partial<Departure> = {}): Departure {
  const due = NOW + 5 * 60;
  return {
    tripId: 'trip1',
    route: '49',
    headsign: 'Bramley',
    due,
    expected: due,
    busId: 'bus1',
    status: 'onTime',
    alertId: null,
    ...changes,
  };
}

export function aCity({ buses = [], alerts = [], ...changes }: Partial<LiveSnapshot> = {}): LiveState {
  return fromSnapshot({
    seq: 1,
    at: NOW,
    now: NOW,
    mode: 'recorded',
    city: 'Leeds',
    bounds: [-1.72, 53.73, -1.4, 53.9],
    recent: {},
    notice: null,
    buses,
    alerts,
    ...changes,
  });
}

/** A store that always shows the same thing, until `show` is called. */
export function aStore(first: LiveView, secondsSince = 0) {
  let view = first;
  const listeners = new Set<() => void>();
  const store: LiveStore = {
    getState: () => view,
    serverTime: () => NOW + secondsSince,
    subscribe: (listener) => {
      listeners.add(listener);
      return () => void listeners.delete(listener);
    },
    start: () => () => {},
  };
  return {
    store,
    show(next: LiveView) {
      view = next;
      listeners.forEach((listener) => listener());
    },
  };
}
