import { beforeEach, expect, test, vi } from 'vitest';
import type { ReplaySeries } from '../shared/types';
import { createReplayLoader } from './replayLoader';

const FROM = 1000;
const TO = 3000;

type Request = { from: number; signal: AbortSignal; answer: (series: ReplaySeries[]) => void; fail: () => void };
let requests: Request[];
const settle = () => new Promise((resolve) => setTimeout(resolve));

const load = (address: string, { signal }: RequestInit = {}) =>
  new Promise<Response>((resolve, reject) => {
    requests.push({
      from: Number(new URL(address, 'http://localhost').searchParams.get('from')),
      signal: signal!,
      answer: (series) => resolve(Response.json(series)),
      fail: () => reject(new Error('offline')),
    });
  });

const series = (points: ReplaySeries['points'], changes: Partial<ReplaySeries> = {}): ReplaySeries => ({
  id: 'bus1',
  route: '49',
  lineId: 'north',
  points,
  ...changes,
});

const starts = () => requests.map((request) => request.from);
const newLoader = () => createReplayLoader({ id: 'run', from: FROM, to: TO }, load);

beforeEach(() => {
  requests = [];
  vi.useRealTimers();
});

test('asks for the current part and the next one, once each', () => {
  const loader = newLoader();
  loader.prepare(1010);
  loader.prepare(1020);
  expect(starts()).toEqual([1000, 1300]);
});

test('fetches the next part before it is needed', () => {
  const loader = newLoader();
  loader.prepare(1010);
  loader.prepare(1301);
  expect(starts()).toEqual([1000, 1300, 1600]);
});

test('is not ready until the parts around the time have arrived', async () => {
  const loader = newLoader();
  loader.prepare(1010);
  expect(loader.isReady(1010)).toBe(false);
  requests[0]!.answer([]);
  await settle();
  expect(loader.isReady(1010)).toBe(true);
  expect(loader.isReady(1290)).toBe(false); // The next positions are in the next part.
  requests[1]!.answer([]);
  await settle();
  expect(loader.isReady(1290)).toBe(true);
});

test('the end of the recording does not wait for more', async () => {
  const loader = newLoader();
  loader.prepare(2990);
  expect(starts()).toEqual([2800]);
  requests[0]!.answer([]);
  await settle();
  expect(loader.isReady(TO)).toBe(true);
});

test('drops old requests after a jump', () => {
  const loader = newLoader();
  loader.prepare(1010);
  loader.prepare(2500);
  expect(requests.slice(0, 2).map((request) => request.signal.aborted)).toEqual([true, true]);
  expect(starts()).toEqual([1000, 1300, 2500, 2800]);
});

test('tries again after a failure', async () => {
  const loader = newLoader();
  loader.prepare(1010);
  requests[0]!.fail();
  await settle();
  loader.prepare(1010);
  expect(starts()).toEqual([1000, 1300]); // Not straight away
  await new Promise((resolve) => setTimeout(resolve, 1_100));
  loader.prepare(1010);
  expect(starts()).toEqual([1000, 1300, 1000]);
});

test('joins parts, using the state of each bus at the time', async () => {
  const loader = newLoader();
  loader.prepare(1010);
  requests[0]!.answer([
    series([
      [990, 53.8, -1.55, 0, 'onTime'],
      [1280, 53.81, -1.55, 900, 'late'],
    ]),
    series([[1200, 53.9, -1.5, null, 'notMatched']], { id: 'bus2', route: null, lineId: null }),
  ]);
  requests[1]!.answer([
    series([[1280, 53.81, -1.55, 900, 'late']]),
    series([[1310, 53.82, -1.55, 50, 'early']], { route: '50', lineId: 'south' }),
  ]);
  await settle();

  const [early] = loader.busesAt(1100);
  expect(early).toMatchObject({ id: 'bus1', status: 'onTime', route: '49', at: 990 });
  expect(loader.busesAt(1100)).toHaveLength(1); // The other bus has not appeared yet.

  const late = loader.busesAt(1290).find((bus) => bus.id === 'bus1')!;
  expect(late).toMatchObject({ status: 'late', at: 1280 });
  expect(late.fixes.map((fix) => fix.at)).toEqual([990, 1280, 1310]);

  expect(loader.busesAt(1311).find((bus) => bus.id === 'bus1')).toMatchObject({ route: '50', lineId: 'south' });
});

test('a bus that has been silent for five minutes leaves the map', async () => {
  const loader = newLoader();
  loader.prepare(1010);
  requests[0]!.answer([series([[1000, 53.8, -1.55, 0, 'onTime']])]);
  requests[1]!.answer([series([[1000, 53.8, -1.55, 0, 'onTime']])]);
  await settle();
  expect(loader.busesAt(1299)).toHaveLength(1);
  expect(loader.busesAt(1301)).toHaveLength(0);
});
