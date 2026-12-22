import { describe, expect, test } from 'vitest';
import type { Fix, GhostPath, Line } from '../shared/types';
import { ghostAt, pointAlong, positionAt } from './motion';

// 100 m north, then 100 m east.
const corner: Line = {
  id: 'corner',
  points: [
    [-1.55, 53.8],
    [-1.55, 53.801],
    [-1.549, 53.801],
  ],
  metres: [0, 100, 200],
};
const lineOf = (id: string) => (id === 'corner' ? corner : undefined);

const fix = (at: number, along: number | null, lineId: string | null = 'corner', lat = 53.7, lon = -1.6): Fix => ({
  at,
  lat,
  lon,
  along,
  lineId,
});

describe('pointAlong', () => {
  test('gives the point and the direction of travel', () => {
    const point = pointAlong(corner, 50);
    expect(point.lat).toBeCloseTo(53.8005, 6);
    expect(point.lon).toBeCloseTo(-1.55, 6);
    expect(point.bearing).toBeCloseTo(0, 0);
    expect(pointAlong(corner, 150).bearing).toBeCloseTo(90, 0);
  });

  test('stops at the ends of the line', () => {
    expect(pointAlong(corner, -20)).toMatchObject({ lat: 53.8, lon: -1.55 });
    expect(pointAlong(corner, 999)).toMatchObject({ lat: 53.801, lon: -1.549 });
  });
});

describe('positionAt', () => {
  test('halfway in time is halfway along the line, around the corner', () => {
    const position = positionAt([fix(100, 50), fix(120, 200)], 110, lineOf)!; // 125 m
    expect(position.lat).toBeCloseTo(53.801, 6);
    expect(position.lon).toBeCloseTo(-1.54975, 6);
    expect(position.bearing).toBeCloseTo(90, 0);
  });

  test('uses the two fixes around the time, however many there are', () => {
    const position = positionAt([fix(100, 0), fix(120, 50), fix(140, 100), fix(160, 200)], 130, lineOf)!;
    expect(position.lat).toBeCloseTo(53.80075, 6);
  });

  test('after the last fix it stays there and never moves ahead', () => {
    const fixes = [fix(100, 50), fix(120, 100)];
    expect(positionAt(fixes, 500, lineOf)).toEqual(positionAt(fixes, 120, lineOf));
  });

  test('before the first fix it waits there', () => {
    expect(positionAt([fix(100, 0), fix(120, 50)], 40, lineOf)).toMatchObject({ lat: 53.8, lon: -1.55 });
  });

  test('when the line changes between fixes, it moves in a straight line', () => {
    const position = positionAt([fix(100, 0), fix(120, null, null, 53.9, -1.65)], 110, lineOf)!;
    expect(position.lat).toBeCloseTo(53.85, 6);
    expect(position.lon).toBeCloseTo(-1.6, 6);
  });

  test('until the line has loaded, it moves in a straight line between reported points', () => {
    const position = positionAt([fix(0, 0, 'other', 53.7, -1.6), fix(10, 90, 'other', 53.8, -1.5)], 5, lineOf)!;
    expect(position.lat).toBeCloseTo(53.75, 6);
    expect(position.lon).toBeCloseTo(-1.55, 6);
  });

  test('a bus that has not moved has no direction unless its line gives one', () => {
    expect(positionAt([fix(0, null, null), fix(10, null, null)], 5, lineOf)!.bearing).toBeNull();
    expect(positionAt([fix(0, 50), fix(10, 50)], 5, lineOf)!.bearing).toBeCloseTo(0, 0);
  });

  test('no fixes means no position', () => {
    expect(positionAt([], 100, lineOf)).toBeNull();
  });
});

describe('ghostAt', () => {
  const ghost: GhostPath = {
    lineId: 'corner',
    schedule: [
      [100, 0],
      [200, 100],
      [200, 120],
      [300, 200],
    ],
  };

  test('is null before the first stop time and after the last', () => {
    expect(ghostAt(ghost, 99, corner)).toBeNull();
    expect(ghostAt(ghost, 301, corner)).toBeNull();
  });

  test('is where the timetable says the bus should be', () => {
    expect(ghostAt(ghost, 100, corner)).toMatchObject({ lat: 53.8, lon: -1.55 });
    expect(ghostAt(ghost, 150, corner)!.lat).toBeCloseTo(53.8005, 6);
    expect(ghostAt(ghost, 250, corner)!.lon).toBeCloseTo(-1.5494, 6); // 160 m
  });
});
