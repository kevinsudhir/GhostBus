import { expect, test } from 'vitest';
import type { BusStatus } from './types';
import { describeAge, describeDelay, ukTime, listRoutes } from './format';

test('times are shown in UK time, in winter and in summer', () => {
  expect(ukTime(Date.UTC(2026, 11, 23, 8, 12) / 1000)).toBe('08:12');
  expect(ukTime(Date.UTC(2027, 6, 1, 8, 12) / 1000)).toBe('09:12');
});

test.each<[BusStatus, number | null, string]>([
  ['onTime', 130, 'On time'],
  ['late', 400, '6 min late'],
  ['veryLate', 1100, '18 min late'],
  ['early', -150, '2 min early'],
  ['offRoute', null, 'Away from its route'],
  ['notMatched', null, 'Not matched to a timetable'],
])('a bus that is %s is described', (status, delay, expected) => {
  expect(describeDelay(status, delay)).toBe(expected);
});

test.each([
  [0, 'Updated just now'],
  [1, 'Updated 1 second ago'],
  [12, 'Updated 12 seconds ago'],
  [130, 'Updated 2 minutes ago'],
  [7300, 'Updated 2 hours ago'],
])('an age of %d seconds is easy to read', (seconds, expected) => {
  expect(describeAge(seconds)).toBe(expected);
});

test.each([
  [['49'], 'Route 49'],
  [['1', '2', '3', '4', '5', '6'], 'Routes 1, 2, 3, 4, 5, 6'],
  [['1', '2', '3', '4', '5', '6', '7', 'X6'], 'Routes 1, 2, 3, 4, 5, 6 and 2 more'],
])('lists routes %j', (routes, expected) => {
  expect(listRoutes(routes)).toBe(expected);
});
