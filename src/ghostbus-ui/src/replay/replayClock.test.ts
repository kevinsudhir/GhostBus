import { expect, test } from 'vitest';
import { ReplayClock } from './replayClock';

const clockAt = (speed: number) => {
  const clock = new ReplayClock(1000, 2000, speed);
  clock.play(0);
  return clock;
};

test('at 20x, one real second is twenty seconds', () => {
  expect(clockAt(20).time(1)).toBe(1020);
});

test('pausing holds the time, and playing carries on from there', () => {
  const clock = clockAt(20);
  clock.pause(2);
  expect(clock.time(50)).toBe(1040);
  clock.play(50);
  expect(clock.time(51)).toBe(1060);
});

test('changing speed does not jump', () => {
  const clock = clockAt(20);
  clock.setSpeed(60, 10);
  expect(clock.time(10)).toBe(1200);
  expect(clock.time(11)).toBe(1260);
});

test('waiting for data holds the time without pausing', () => {
  const clock = clockAt(20);
  clock.setWaiting(true, 5);
  expect(clock.time(30)).toBe(1100);
  expect(clock.isPlaying).toBe(true);
  clock.setWaiting(false, 30);
  expect(clock.time(31)).toBe(1120);
});

test('jumping stays inside the recording', () => {
  const clock = clockAt(1);
  clock.seek(1500, 3);
  expect(clock.time(4)).toBe(1501);
  clock.seek(9999, 4);
  expect(clock.time(4)).toBe(2000);
  clock.seek(0, 4);
  expect(clock.time(4)).toBe(1000);
});

test('stops at the end, and playing again starts from the beginning', () => {
  const clock = clockAt(60);
  expect(clock.time(100)).toBe(2000);
  expect(clock.isPlaying).toBe(false);
  clock.play(200);
  expect(clock.time(201)).toBe(1060);
});

test('a clock that loops starts again at the end, and keeps playing', () => {
  const clock = new ReplayClock(1000, 2000, 20, true);
  clock.play(0);
  expect(clock.time(49)).toBe(1980);
  expect(clock.time(51)).toBe(1000);
  expect(clock.isPlaying).toBe(true);
  expect(clock.time(52)).toBe(1020);
});
