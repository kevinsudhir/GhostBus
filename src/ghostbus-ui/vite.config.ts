import { readFileSync } from 'node:fs';
import { gunzipSync } from 'node:zlib';
import react from '@vitejs/plugin-react';
import type { Plugin } from 'vite';
import { defineConfig } from 'vitest/config';
import { recordedAddress } from './src/shared/recordedAddress.ts';

const server = process.env.GHOSTBUS_SERVER ?? 'http://127.0.0.1:5000';
const results = new URL('../../data/demo/results.json.gz', import.meta.url);

/** Puts the saved answers beside the page, so that it needs no server. */
function savedResults(): Plugin {
  return {
    name: 'saved-results',
    transformIndexHtml: (html) => html.replace('Leeds buses moving live', 'A recorded morning of Leeds buses'),
    generateBundle() {
      const answers = JSON.parse(gunzipSync(readFileSync(results)).toString()) as Record<string, unknown>;
      const names = new Set<string>();
      for (const [address, answer] of Object.entries(answers)) {
        const fileName = recordedAddress(address);
        if (names.has(fileName.toLowerCase())) {
          throw new Error(`Two answers would be saved as ${fileName}.`);
        }
        names.add(fileName.toLowerCase());
        this.emitFile({ type: 'asset', fileName, source: JSON.stringify(answer) });
      }
    },
  };
}

export default defineConfig(({ mode }) => ({
  // In the "recorded" build, every address is relative, so it works in any folder of any website.
  ...(mode === 'recorded' && { base: './' }),
  plugins: [react(), mode === 'recorded' && savedResults()],
  build: {
    chunkSizeWarningLimit: 1500, // The map library is about 1 MB on its own.
    outDir: mode === 'recorded' ? 'dist-recorded' : 'dist',
  },
  worker: { format: 'es' },
  server: {
    proxy: {
      '/api': server,
      '/hubs': { target: server, ws: true },
    },
  },
  test: { environment: 'jsdom' },
}));
