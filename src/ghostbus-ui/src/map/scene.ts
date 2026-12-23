import type { LiveStore } from '../live/liveStore';
import type { Frame } from './features';

/** Something the map can show: the live city or a replay. */
export type Scene = {
  /** What to draw now, or null when there is nothing yet. */
  frame: () => Frame | null;
  /** Calls back after each change. The map only needs this when it is not animating. */
  subscribe: (listener: () => void) => () => void;
};

/**
 * How far behind the server's time buses are drawn. In a recording of Leeds, 35% of movement had not yet
 * arrived 30 seconds later, but only 0.4% had not arrived after 60. Less than this makes buses stop and start.
 */
export const DRAWN_BEHIND_SECONDS = 60;

export function liveScene(store: LiveStore): Scene {
  return {
    subscribe: store.subscribe,
    frame() {
      const { city } = store.getState();
      const now = store.serverTime();
      return (
        city && {
          time: now - DRAWN_BEHIND_SECONDS,
          now,
          buses: [...city.buses.values()],
          alerts: [...city.alerts.values()],
        }
      );
    },
  };
}
