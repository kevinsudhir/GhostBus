import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import type { Line } from '../shared/types';
import { createLineStore } from './lines';

const line: Line = { id: 'a b', points: [], metres: [] };
const load = vi.fn<(address: string) => Promise<Response>>();
const settle = () => vi.advanceTimersByTimeAsync(0);

beforeEach(() => {
  vi.useFakeTimers();
  load.mockReset();
});
afterEach(() => vi.useRealTimers());

test('loads a line the first time it is needed, and only once', async () => {
  load.mockImplementation(async () => Response.json(line));
  const lines = createLineStore(load);

  expect(lines.get('a b')).toBeUndefined();
  expect(lines.get('a b')).toBeUndefined();
  await settle();

  expect(lines.get('a b')).toEqual(line);
  expect(load.mock.calls).toEqual([['/api/lines/a%20b']]);
});

test('tries again a little later after a failure', async () => {
  load.mockRejectedValueOnce(new Error('offline')).mockResolvedValueOnce(new Response('', { status: 503 }));
  load.mockImplementation(async () => Response.json(line));
  const lines = createLineStore(load);

  for (let attempt = 0; attempt < 2; attempt++) {
    lines.get('a b');
    await settle();
    lines.get('a b');
    expect(load).toHaveBeenCalledTimes(attempt + 1);
    await vi.advanceTimersByTimeAsync(5_000);
  }
  lines.get('a b');
  await settle();

  expect(lines.get('a b')).toEqual(line);
});

test('does not keep asking for a line that does not exist', async () => {
  load.mockImplementation(async () => new Response('', { status: 404 }));
  const lines = createLineStore(load);

  lines.get('gone');
  await vi.advanceTimersByTimeAsync(60_000);
  lines.get('gone');

  expect(load).toHaveBeenCalledTimes(1);
});
