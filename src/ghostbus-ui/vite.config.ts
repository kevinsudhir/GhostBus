import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

const server = process.env.GHOSTBUS_SERVER ?? 'http://127.0.0.1:5000';

export default defineConfig({
  plugins: [react()],
  build: { chunkSizeWarningLimit: 1500 }, // The map library is about 1 MB on its own.
  worker: { format: 'es' },
  server: {
    proxy: {
      '/api': server,
      '/hubs': { target: server, ws: true },
    },
  },
  test: { environment: 'jsdom' },
});
