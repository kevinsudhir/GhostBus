import { expect, test } from 'vitest';
import { partAddress, partCount } from './replayParts';

test('a recording is split into five-minute parts, and the last one can be shorter', () => {
  const run = { id: 'day', from: 1000, to: 1700 };
  expect(partCount(run)).toBe(3);
  expect(partAddress(run, 0)).toBe('/api/replay/day/positions?from=1000&to=1300');
  expect(partAddress(run, 2)).toBe('/api/replay/day/positions?from=1600&to=1700');
});

test('a recording always has at least one part', () => {
  expect(partCount({ id: 'day', from: 1000, to: 1000 })).toBe(1);
});
