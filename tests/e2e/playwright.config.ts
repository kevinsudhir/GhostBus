import { defineConfig } from '@playwright/test';

/** Needs the demo to be running: docker compose up --build. */
export default defineConfig({
  outputDir: 'results',
  timeout: 120_000,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['github']] : 'list',
  use: {
    baseURL: process.env.DEMO_ADDRESS ?? 'http://localhost:8080',
    channel: process.env.BROWSER_CHANNEL, // For example "msedge", to use a browser that is already installed.
    trace: 'retain-on-failure',
    viewport: { width: 1280, height: 800 },
  },
});
