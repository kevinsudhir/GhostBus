import { afterEach, expect, test, vi } from 'vitest';
import { createLiveStore } from './liveStore';
import { createRecordedConnection } from './recordedConnection';

afterEach(() => vi.unstubAllGlobals());

const city = {
  seq: 0,
  at: 1000,
  now: 1000,
  mode: 'recorded',
  city: 'Leeds',
  bounds: [-1.7, 53.7, -1.4, 53.9],
  buses: [],
  recent: {},
  alerts: [],
  notice: null,
};

test('the city comes from a file, and no server is needed', async () => {
  vi.stubGlobal('fetch', async () => Response.json(city));
  const store = createLiveStore(createRecordedConnection());
  const stop = store.start();
  await vi.waitFor(() => expect(store.getState().city?.city).toBe('Leeds'));
  expect(store.getState().connection).toBe('connected');
  stop();
});

test('a failed download is reported, so the store tries again', async () => {
  vi.stubGlobal('fetch', async () => new Response('', { status: 500 }));
  await expect(createRecordedConnection().getSnapshot()).rejects.toThrow('500');
});
