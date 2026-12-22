import { describe, expect, test } from 'vitest';
import type { Alert, Bus, LiveSnapshot, LiveUpdate } from '../shared/types';
import { applyUpdate, fromSnapshot, type LiveState } from './liveState';

const bus = (id: string, at: number, along = 0): Bus => ({
  id,
  at,
  along,
  lat: 53.8,
  lon: -1.55,
  bearing: null,
  lineId: 'line',
  routeId: 'r1',
  route: '49',
  status: 'onTime',
  delaySec: 0,
});

const alert = (id: string, closedAt: number | null = null): Alert => ({
  id,
  closedAt,
  kind: 'possibleGhost',
  routeId: 'r1',
  route: '49',
  message: 'No sign of this bus',
  lat: 53.8,
  lon: -1.55,
  raisedAt: 1000,
  outcome: closedAt === null ? 'open' : 'startedLate',
  busIds: [],
  ghost: null,
});

const snapshot = (changes: Partial<LiveSnapshot> = {}): LiveSnapshot => ({
  seq: 5,
  at: 1000,
  now: 1000,
  mode: 'recorded',
  city: 'Leeds',
  bounds: [-1.72, 53.73, -1.4, 53.9],
  buses: [bus('bus1', 990, 100)],
  recent: {},
  alerts: [alert('ghost')],
  notice: null,
  ...changes,
});

const update = (changes: Partial<LiveUpdate> = {}): LiveUpdate => ({
  seq: 6,
  at: 1020,
  buses: [],
  removed: [],
  alerts: [],
  notice: null,
  ...changes,
});

const applied = (state: LiveState, change: LiveUpdate): LiveState => {
  const result = applyUpdate(state, change);
  if (result === 'resync') {
    throw new Error('The update was not applied.');
  }
  return result;
};

const fixTimes = (state: LiveState, id: string) => state.buses.get(id)!.fixes.map((fix) => fix.at);

describe('fromSnapshot', () => {
  test('gives each bus its recent positions, so it can move straight away', () => {
    const recent = { bus1: [bus('bus1', 930, 0), bus('bus1', 960, 50), bus('bus1', 990, 100)] };
    expect(fixTimes(fromSnapshot(snapshot({ recent })), 'bus1')).toEqual([930, 960, 990]);
  });

  test('a silent bus with no recent positions still has its last one', () => {
    expect(fixTimes(fromSnapshot(snapshot()), 'bus1')).toEqual([990]);
  });
});

describe('applyUpdate', () => {
  const state = fromSnapshot(snapshot());

  test('ignores a number it has already seen', () => {
    expect(applyUpdate(state, update({ seq: 5, removed: ['bus1'] }))).toBe(state);
  });

  test('asks for a new picture when a number is skipped', () => {
    expect(applyUpdate(state, update({ seq: 7 }))).toBe('resync');
  });

  test('adds, moves and removes buses', () => {
    const moved = applied(state, update({ buses: [bus('bus1', 1015, 200), bus('bus2', 1010)] }));
    expect(fixTimes(moved, 'bus1')).toEqual([990, 1015]);
    expect([...moved.buses.keys()]).toEqual(['bus1', 'bus2']);

    const gone = applied(moved, update({ seq: 7, removed: ['bus1'] }));
    expect([...gone.buses.keys()]).toEqual(['bus2']);
  });

  test('does not change the earlier state', () => {
    applied(state, update({ buses: [bus('bus1', 1015)], removed: [] }));
    expect(fixTimes(state, 'bus1')).toEqual([990]);
  });

  test('forgets positions that are too old to draw, but keeps the one before them', () => {
    let latest = state;
    for (let step = 1; step <= 10; step++) {
      latest = applied(latest, update({ seq: 5 + step, at: 1000 + step * 20, buses: [bus('bus1', 990 + step * 20)] }));
    }
    expect(fixTimes(latest, 'bus1')).toEqual([1070, 1090, 1110, 1130, 1150, 1170, 1190]);
  });

  test('keeps open alerts and drops closed ones', () => {
    const result = applied(state, update({ alerts: [alert('ghost', 1020), alert('new')] }));
    expect([...result.alerts.keys()]).toEqual(['new']);
  });

  test('takes the latest notice, including no notice', () => {
    const noticed = applied(state, update({ notice: 'Live data has stopped arriving.' }));
    expect(noticed.notice).toBe('Live data has stopped arriving.');
    expect(applied(noticed, update({ seq: 7 })).notice).toBeNull();
  });
});
