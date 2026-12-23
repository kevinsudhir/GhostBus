import type { LiveSnapshot, LiveUpdate } from '../shared/types';
import { applyUpdate, fromSnapshot, type LiveState } from './liveState';
import { ServerClock } from './serverClock';

const RETRY_MS = 3_000;
const HIDDEN_LIMIT_MS = 60_000;

/** What the store needs from the server, so tests can take its place. */
export type LiveConnection = {
  update: (update: LiveUpdate) => void;
  reconnecting: () => void;
  reconnected: () => void;
  start: () => Promise<void>;
  getSnapshot: () => Promise<LiveSnapshot>;
  stop: () => Promise<void>;
};

export type LiveView = { connection: 'connecting' | 'connected'; city: LiveState | null };

/**
 * Keeps the latest picture of the city. It fetches the whole picture once, applies the changes that
 * follow, and starts again whenever something may have been missed.
 */
export function createLiveStore(server: LiveConnection) {
  const clock = new ServerClock();
  const listeners = new Set<() => void>();
  let view: LiveView = { connection: 'connecting', city: null };
  let waiting: LiveUpdate[] | null = null; // Updates that arrive while the picture is being fetched
  let hiddenAt: number | null = null;
  let retry: ReturnType<typeof setTimeout> | undefined;
  let isRunning = false;
  let hasConnected = false;

  function show(change: Partial<LiveView>) {
    view = { ...view, ...change };
    for (const listener of listeners) {
      listener();
    }
  }

  function retryLater(action: () => Promise<void>) {
    clearTimeout(retry);
    if (isRunning) {
      retry = setTimeout(() => void action(), RETRY_MS);
    }
  }

  async function connect() {
    try {
      await server.start();
    } catch {
      retryLater(connect);
      return;
    }
    hasConnected = true;
    await fetchPicture();
  }

  async function fetchPicture() {
    if (waiting || !isRunning || !hasConnected) {
      return;
    }

    waiting = [];
    try {
      const snapshot = await server.getSnapshot();
      const missed = waiting;
      waiting = null;
      if (!isRunning) {
        return;
      }
      clock.sync(snapshot.now, seconds());
      show({ connection: 'connected', city: fromSnapshot(snapshot) });
      missed.forEach(receive);
    } catch {
      waiting = null;
      retryLater(fetchPicture);
    }
  }

  function receive(update: LiveUpdate) {
    if (!isRunning) {
      return;
    }
    if (waiting) {
      waiting.push(update);
      return;
    }

    const next = view.city ? applyUpdate(view.city, update) : 'resync';
    if (next === 'resync') {
      void fetchPicture();
    } else if (next !== view.city) {
      clock.sync(update.at, seconds());
      show({ city: next });
    }
  }

  function onVisibilityChange() {
    if (document.hidden) {
      hiddenAt = Date.now();
    } else if (hiddenAt !== null && Date.now() - hiddenAt > HIDDEN_LIMIT_MS) {
      void fetchPicture();
    }
  }

  return {
    getState: () => view,

    /** The city's time now, in Unix seconds. */
    serverTime: () => clock.time(seconds()),

    subscribe(listener: () => void) {
      listeners.add(listener);
      return () => void listeners.delete(listener);
    },

    /** Connects until the returned function is called. */
    start() {
      isRunning = true;
      hasConnected = false;
      server.update = receive;
      server.reconnecting = () => show({ connection: 'connecting' });
      server.reconnected = () => void fetchPicture();
      document.addEventListener('visibilitychange', onVisibilityChange);
      void connect();
      return () => {
        isRunning = false;
        clearTimeout(retry);
        document.removeEventListener('visibilitychange', onVisibilityChange);
        void server.stop();
      };
    },
  };
}

export type LiveStore = ReturnType<typeof createLiveStore>;

function seconds(): number {
  return performance.now() / 1000;
}
