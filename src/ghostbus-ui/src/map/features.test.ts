import { describe, expect, test } from 'vitest';
import type { TrackedBus } from '../live/liveState';
import { nothingHidden } from '../shared/filter';
import type { Line } from '../shared/types';
import { aBus, aGhost, anAlert, NOW } from '../testData';
import {
  busFeatures,
  ghostFeatures,
  type Frame,
  highlightedLines,
  locate,
  nearest,
  trailCoordinates,
} from './features';

const line: Line = {
  id: 'north',
  points: [
    [-1.55, 53.8],
    [-1.55, 53.81],
  ],
  metres: [0, 1000],
};
const lineOf = (id: string) => (id === 'north' ? line : undefined);
const everything = { route: null, selection: null, hidden: nothingHidden };

/** Travels the whole line in the 20 seconds around the drawn time. */
const time = NOW - 60;
const moving = (changes: Partial<TrackedBus> = {}): TrackedBus => {
  const end = { ...aBus({ at: time + 10, lat: 53.81, along: 1000 }), ...changes };
  return { ...end, fixes: [{ ...end, at: time - 10, lat: 53.8, along: 0 }, end] };
};
const frame = (changes: Partial<Frame> = {}): Frame => ({ time, now: NOW, buses: [], alerts: [], ...changes });

describe('busFeatures', () => {
  test('draws buses where they were at the drawn time', () => {
    const [feature] = busFeatures(frame({ buses: [moving({ status: 'late' })] }), everything, lineOf).features;
    expect(feature!.geometry.coordinates[1]).toBeCloseTo(53.805, 6);
    expect(feature!.properties).toMatchObject({ id: 'bus1', status: 'late', opacity: 1, selected: false });
    expect(feature!.properties.bearing).toBeCloseTo(0);
  });

  test('fades a bus after two minutes without an update', () => {
    const opacity = (secondsAgo: number) =>
      busFeatures(frame({ buses: [aBus({ at: NOW - secondsAgo })] }), everything, lineOf).features[0]!.properties
        .opacity;
    expect(opacity(120)).toBe(1);
    expect(opacity(135)).toBeLessThan(1);
    expect(opacity(280)).toBeCloseTo(0.3);
  });

  test('fades other routes when one is chosen', () => {
    const buses = [aBus(), aBus({ id: 'other', route: '1' })];
    const { features } = busFeatures(frame({ buses }), { route: '49', selection: null, hidden: nothingHidden }, lineOf);
    expect(features.map((feature) => feature.properties.opacity)).toEqual([1, 0.12]);
  });

  test('marks the selected bus, and every bus in a selected alert', () => {
    const buses = [aBus(), aBus({ id: 'bus2' }), aBus({ id: 'bus3' })];
    const alerts = [anAlert({ id: 'bunch', busIds: ['bus1', 'bus2'] })];
    const selected = (selection: { kind: 'bus' | 'alert'; id: string }) =>
      busFeatures(frame({ buses, alerts }), { ...everything, selection: { ...selection, from: 'map' } }, lineOf)
        .features.filter((feature) => feature.properties.selected)
        .map((feature) => feature.properties.id);
    expect(selected({ kind: 'bus', id: 'bus3' })).toEqual(['bus3']);
    expect(selected({ kind: 'alert', id: 'bunch' })).toEqual(['bus1', 'bus2']);
  });
});

test('filters leave out buses and ghosts, but never the selected one', () => {
  const buses = [aBus(), aBus({ id: 'late', status: 'late' })];
  const hidden = new Set(['onTime', 'possibleGhost'] as const);
  const drawn = (kind: 'bus' | 'alert', id: string) => {
    const emphasis = { route: null, hidden, selection: { kind, id, from: 'map' as const } };
    const all = frame({ buses, alerts: [aGhost()] });
    return [...busFeatures(all, emphasis, lineOf).features, ...ghostFeatures(all, emphasis, lineOf).features].map(
      ({ properties }) => properties.id,
    );
  };
  expect(drawn('bus', 'late')).toEqual(['late']);
  expect(drawn('bus', 'bus1')).toEqual(['bus1', 'late']);
  expect(drawn('alert', 'ghost:1')).toEqual(['late', 'ghost:1']);
});

describe('ghostFeatures', () => {
  // Due to start at 08:12, and drawn at 08:19, 7 minutes into a 20-minute trip.
  test('draws a possible ghost where the timetable says it should be', () => {
    const [feature] = ghostFeatures(frame({ alerts: [aGhost()] }), everything, lineOf).features;
    expect(feature!.geometry.coordinates[1]).toBeCloseTo(53.8035, 6);
    expect(feature!.properties).toEqual({ id: 'ghost:1', opacity: 1, selected: false });
  });

  test('leaves out other alerts, ghosts that should have finished, and lines still loading', () => {
    const loading = aGhost({ ghost: { ...aGhost().ghost!, lineId: 'loading' } });
    expect(ghostFeatures(frame({ alerts: [anAlert(), loading] }), everything, lineOf).features).toEqual([]);
    expect(ghostFeatures(frame({ alerts: [aGhost()], time: NOW + 5000 }), everything, lineOf).features).toEqual([]);
  });
});

describe('locate', () => {
  const at = (kind: 'bus' | 'alert', id: string) =>
    locate(
      { kind, id, from: 'list' },
      frame({ buses: [moving()], alerts: [aGhost(), anAlert(), anAlert({ id: 'gone', busIds: ['x'] })] }),
      lineOf,
    );

  test('finds a bus, a ghost, and the bus an alert is about, where they are drawn', () => {
    expect(at('bus', 'bus1')!.lat).toBeCloseTo(53.805, 6);
    expect(at('alert', 'ghost:1')!.lat).toBeCloseTo(53.8035, 6);
    expect(at('alert', 'late:1')!.lat).toBeCloseTo(53.805, 6);
  });

  test("uses the alert's own place when its bus has gone", () => {
    expect(at('alert', 'gone')).toMatchObject({ lat: 53.81, lon: -1.56 });
  });

  test('is null for something that is no longer there', () => {
    expect(at('bus', 'x')).toBeNull();
    expect(at('alert', 'x')).toBeNull();
  });
});

describe('highlightedLines', () => {
  const buses = [aBus(), aBus({ id: 'b', lineId: 'south' }), aBus({ id: 'c', route: '1', lineId: 'other' })];
  const lines = (route: string | null, kind?: 'bus' | 'alert', id = '') =>
    highlightedLines(frame({ buses, alerts: [aGhost()] }), {
      route,
      selection: kind ? { kind, id, from: 'map' } : null,
    });

  test('are the lines of a selection, or else of the chosen route', () => {
    expect(lines(null)).toEqual([]);
    expect(lines('49')).toEqual(['north', 'south']);
    expect(lines('49', 'bus', 'c')).toEqual(['other']);
    expect(lines(null, 'alert', 'ghost:1')).toEqual(['north']);
  });
});

test('a click chooses the nearest thing, not the one on top', () => {
  const things = [
    { id: 'on top', x: 30, y: 0 },
    { id: 'near', x: 12, y: 0 },
  ];
  expect(nearest(things, { x: 10, y: 0 }, (thing) => thing)?.id).toBe('near');
  expect(nearest([], { x: 10, y: 0 }, () => ({ x: 0, y: 0 }))).toBeUndefined();
});

test('a trail ends where the bus is drawn, not where it has since moved to', () => {
  const trail: [number, number, number][] = [
    [-1.55, 53.8, time - 10],
    [-1.55, 53.81, time + 10],
  ];
  const drawn = trailCoordinates(trail, moving(), time, lineOf);
  expect(drawn).toHaveLength(2);
  expect(drawn[1]![1]).toBeCloseTo(53.805, 6);
});
