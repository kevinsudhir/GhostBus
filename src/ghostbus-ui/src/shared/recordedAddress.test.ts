import { expect, test } from 'vitest';
import { recordedAddress } from './recordedAddress';

test.each([
  ['/api/replay/runs', 'data/replay/runs.json'],
  ['/api/replay/recording/positions?from=100&to=400', 'data/replay/recording/positions-from-100-to-400.json'],
  ['/api/lines/ab_12', 'data/lines/ab_12.json'],
  ['/api/routes/a%2Fb/days/2026-12-23', 'data/routes/a-2Fb/days/2026-12-23.json'],
])('the answer to %s is kept in %s', (address, file) => {
  expect(recordedAddress(address)).toBe(file);
});
