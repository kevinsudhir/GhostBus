import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import type { LiveSnapshot, LiveUpdate } from '../shared/types';
import { createLiveStore, type LiveConnection } from './liveStore';

const snapshot = (seq: number): LiveSnapshot => ({
  seq,
  at: 1000,
  now: 1000,
  mode: 'recorded',
  city: 'Leeds',
  bounds: [-1.72, 53.73, -1.4, 53.9],
  buses: [],
  recent: {},
  alerts: [],
  notice: null,
});
const update = (seq: number): LiveUpdate => ({ seq, at: 1020, buses: [], removed: [], alerts: [], notice: null });

/** A server under the test's control. */
class FakeConnection implements LiveConnection {
  seq = 1;
  snapshots = 0;
  startFailures = 0;
  snapshotFailures = 0;
  beforeSnapshot: () => void = () => {};
  update: (update: LiveUpdate) => void = () => {};
  reconnecting: () => void = () => {};
  reconnected: () => void = () => {};

  isStarted = false;

  async start() {
    if (this.startFailures-- > 0) {
      throw new Error('The server is not running.');
    }
    this.isStarted = true;
  }

  async getSnapshot() {
    if (!this.isStarted) {
      throw new Error('There is no connection.');
    }
    this.snapshots++;
    if (this.snapshotFailures-- > 0) {
      throw new Error('The connection dropped.');
    }
    const result = snapshot(this.seq);
    this.beforeSnapshot();
    return result;
  }

  async stop() {}
}

const settle = () => vi.advanceTimersByTimeAsync(0);

function setHidden(hidden: boolean) {
  vi.spyOn(document, 'hidden', 'get').mockReturnValue(hidden);
  document.dispatchEvent(new Event('visibilitychange'));
}

describe('live store', () => {
  let server: FakeConnection;
  let store: ReturnType<typeof createLiveStore>;
  let stop: () => void;

  beforeEach(async () => {
    vi.useFakeTimers();
    server = new FakeConnection();
    store = createLiveStore(server);
    stop = store.start();
    await settle();
  });

  afterEach(() => {
    stop();
    vi.restoreAllMocks();
    vi.useRealTimers();
  });

  test('fetches the whole picture, then applies updates', () => {
    expect(store.getState().city?.seq).toBe(1);
    server.update(update(2));
    expect(store.getState().city?.seq).toBe(2);
    expect(server.snapshots).toBe(1);
  });

  test('tells subscribers about each change until they leave', () => {
    const listener = vi.fn<() => void>();
    const leave = store.subscribe(listener);
    server.update(update(2));
    expect(listener).toHaveBeenCalledTimes(1);
    leave();
    server.update(update(3));
    expect(listener).toHaveBeenCalledTimes(1);
  });

  test('fetches a new picture after missing an update', async () => {
    server.seq = 9;
    server.update(update(9));
    await settle();
    expect(store.getState().city?.seq).toBe(9);
  });

  test('an update that arrives while the picture is being fetched is not lost', async () => {
    server.seq = 9;
    server.beforeSnapshot = () => server.update(update(10));
    server.update(update(9));
    await settle();
    expect(store.getState().city?.seq).toBe(10);
    expect(server.snapshots).toBe(2);
  });

  test('fetches a new picture after reconnecting', async () => {
    server.reconnecting();
    expect(store.getState().connection).toBe('connecting');
    server.seq = 40;
    server.reconnected();
    await settle();
    expect(store.getState()).toMatchObject({ connection: 'connected', city: { seq: 40 } });
  });

  test('fetches a new picture when the page is shown again after more than a minute', async () => {
    setHidden(true);
    await vi.advanceTimersByTimeAsync(61_000);
    setHidden(false);
    await settle();
    expect(server.snapshots).toBe(2);
  });

  test('keeps going after a short time hidden', async () => {
    setHidden(true);
    await vi.advanceTimersByTimeAsync(30_000);
    setHidden(false);
    await settle();
    expect(server.snapshots).toBe(1);
  });

  test('tries again when the picture cannot be fetched', async () => {
    server.snapshotFailures = 1;
    server.seq = 9;
    server.update(update(9));
    await vi.advanceTimersByTimeAsync(5_000);
    expect(store.getState().city?.seq).toBe(9);
  });

  test('keeps trying when the server is not running yet', async () => {
    stop();
    server = new FakeConnection();
    server.startFailures = 2;
    store = createLiveStore(server);
    stop = store.start();
    await settle();
    expect(store.getState().connection).toBe('connecting');
    await vi.advanceTimersByTimeAsync(10_000);
    expect(store.getState()).toMatchObject({ connection: 'connected', city: { seq: 1 } });
  });

  test('still connects when the visitor comes back to the tab before the server has started', async () => {
    stop();
    server = new FakeConnection();
    server.startFailures = 30;
    store = createLiveStore(server);
    stop = store.start();
    await settle();
    setHidden(true);
    await vi.advanceTimersByTimeAsync(61_000);
    setHidden(false);
    await vi.advanceTimersByTimeAsync(60_000);
    expect(store.getState()).toMatchObject({ connection: 'connected', city: { seq: 1 } });
  });

  test('stops listening when it is stopped', async () => {
    stop();
    server.update(update(2));
    setHidden(true);
    await vi.advanceTimersByTimeAsync(61_000);
    setHidden(false);
    await settle();
    expect(server.snapshots).toBe(1);
    expect(store.getState().city?.seq).toBe(1);
  });
});
