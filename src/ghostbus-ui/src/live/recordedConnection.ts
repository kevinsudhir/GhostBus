import { getData } from '../shared/getData';
import type { LiveSnapshot } from '../shared/types';
import type { LiveConnection } from './liveStore';

/** Takes the server's place in the build without one. It only knows the city, because the replay has the buses. */
export function createRecordedConnection(): LiveConnection {
  return {
    update: () => {},
    reconnecting: () => {},
    reconnected: () => {},
    start: async () => {},
    async getSnapshot() {
      const response = await getData('/api/city');
      if (!response.ok) {
        throw new Error(`The city could not be loaded: ${response.status}`);
      }
      return (await response.json()) as LiveSnapshot;
    },
    stop: async () => {},
  };
}
