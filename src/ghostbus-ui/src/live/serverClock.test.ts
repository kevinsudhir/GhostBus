import { expect, test } from 'vitest';
import { ServerClock } from './serverClock';

test('counts on from the time the server gave', () => {
  const clock = new ServerClock();
  clock.sync(1000, 50);
  expect(clock.time(53)).toBeCloseTo(1003);
});

test('a small difference is absorbed gradually, so buses do not jump', () => {
  const clock = new ServerClock();
  clock.sync(1000, 0);
  clock.sync(1021, 20); // One second ahead
  expect(clock.time(20)).toBeCloseTo(1020);
  expect(clock.time(25)).toBeCloseTo(1025.5);
  expect(clock.time(40)).toBeCloseTo(1041);
});

test('time never runs backwards while a small difference is absorbed', () => {
  const clock = new ServerClock();
  clock.sync(1000, 0);
  clock.sync(1017, 20);
  expect(clock.time(21)).toBeGreaterThan(clock.time(20));
  expect(clock.time(60)).toBeCloseTo(1057);
});

test('a large difference is corrected at once, for example after the laptop was asleep', () => {
  const clock = new ServerClock();
  clock.sync(1000, 0);
  clock.sync(8000, 20);
  expect(clock.time(20)).toBeCloseTo(8000);
});
