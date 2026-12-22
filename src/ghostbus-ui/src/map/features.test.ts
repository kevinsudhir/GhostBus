import { describe, expect, test } from 'vitest';
import type { TrackedBus } from '../live/liveState';
import type { Alert, Line } from '../shared/types';
import { busFeatures, DRAWN_BEHIND_SECONDS, ghostFeatures } from './features';

const line: Line = {
  id: 'north',
  points: [
    [-1.55, 53.8],
    [-1.55, 53.81],
  ],
  metres: [0, 1000],
};
const lineOf = (id: string) => (id === 'north' ? line : undefined);
const now = 10_000;

const bus = (lastSeen: number): TrackedBus => {
  const fix = { at: lastSeen, lat: 53.81, lon: -1.55, along: 1000, lineId: 'north' };
  return {
    ...fix,
    id: 'bus1',
    bearing: null,
    routeId: 'r1',
    route: '49',
    status: 'late',
    delaySec: 400,
    fixes: [{ ...fix, at: lastSeen - 20, lat: 53.8, along: 0 }, fix],
  };
};

const ghost: Alert = {
  id: 'ghost',
  kind: 'possibleGhost',
  routeId: 'r1',
  route: '49',
  message: '',
  lat: 53.8,
  lon: -1.55,
  raisedAt: 0,
  closedAt: null,
  outcome: 'open',
  busIds: [],
  ghost: {
    lineId: 'north',
    schedule: [
      [now - DRAWN_BEHIND_SECONDS - 50, 0],
      [now - DRAWN_BEHIND_SECONDS + 50, 1000],
    ],
  },
};

describe('busFeatures', () => {
  test('draws buses a minute behind the server', () => {
    const [feature] = busFeatures([bus(now - DRAWN_BEHIND_SECONDS + 10)], now, lineOf).features;
    expect(feature!.geometry.coordinates[1]).toBeCloseTo(53.805, 6);
    expect(feature!.properties).toMatchObject({ id: 'bus1', status: 'late', opacity: 1 });
    expect(feature!.properties.bearing).toBeCloseTo(0);
  });

  test('fades a bus after two minutes without an update', () => {
    const opacity = (secondsAgo: number) =>
      busFeatures([bus(now - secondsAgo)], now, lineOf).features[0]!.properties.opacity;
    expect(opacity(120)).toBe(1);
    expect(opacity(135)).toBeLessThan(1);
    expect(opacity(280)).toBeCloseTo(0.3);
  });
});

describe('ghostFeatures', () => {
  test('draws a possible ghost where the timetable says it should be', () => {
    const [feature] = ghostFeatures([ghost], now, lineOf).features;
    expect(feature!.geometry.coordinates[1]).toBeCloseTo(53.805, 6);
    expect(feature!.properties.id).toBe('ghost');
  });

  test('leaves out other alerts, ghosts that should have finished, and lines still loading', () => {
    const others: Alert[] = [
      { ...ghost, ghost: null },
      { ...ghost, ghost: { ...ghost.ghost!, lineId: 'loading' } },
    ];
    expect(ghostFeatures(others, now, lineOf).features).toEqual([]);
    expect(ghostFeatures([ghost], now + 1000, lineOf).features).toEqual([]);
  });
});
