import { getData } from '../shared/getData';
import type { Line } from '../shared/types';

const RETRY_MS = 5_000;

type Entry = { line?: Line };

/** Loads route lines when they are first needed. The browser keeps them for a day. */
export function createLineStore(load: (address: string) => Promise<Response> = getData) {
  const entries = new Map<string, Entry>();

  async function fetchLine(id: string, entry: Entry) {
    try {
      const response = await load(`/api/lines/${encodeURIComponent(id)}`);
      if (response.status === 404) {
        return; // It will not appear later, because lines never change.
      }
      if (!response.ok) {
        throw new Error(`The line could not be loaded: ${response.status}`);
      }
      entry.line = (await response.json()) as Line;
    } catch {
      // Until it loads, buses move in straight lines.
      setTimeout(() => entries.delete(id), RETRY_MS);
    }
  }

  return {
    get(id: string): Line | undefined {
      let entry = entries.get(id);
      if (!entry) {
        entry = {};
        entries.set(id, entry);
        void fetchLine(id, entry);
      }
      return entry.line;
    },
  };
}
