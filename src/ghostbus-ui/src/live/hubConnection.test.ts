import { expect, test } from 'vitest';
import { waitBeforeRetry } from './hubConnection';

test('tries again quickly at first, then every five seconds for as long as it takes', () => {
  expect([0, 1, 2, 3, 50].map(waitBeforeRetry)).toEqual([1_000, 2_000, 4_000, 5_000, 5_000]);
});
