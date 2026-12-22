import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { LivePage } from './LivePage';
import { fromSnapshot } from './liveState';
import type { LiveStore, LiveView } from './liveStore';

vi.mock('../map/BusMap', () => ({ BusMap: () => null })); // The map needs a real browser.
afterEach(cleanup);

const city = fromSnapshot({
  seq: 1,
  at: 1000,
  now: 1000,
  mode: 'recorded',
  city: 'Leeds',
  bounds: [-1.72, 53.73, -1.4, 53.9],
  buses: [],
  recent: {},
  alerts: [],
  notice: 'Ghost bus checks are paused.',
});

test.each<[string, LiveView, string]>([
  ['connecting for the first time', { connection: 'connecting', city: null }, 'Connecting to the buses.'],
  ['the connection is lost', { connection: 'connecting', city }, 'Connection lost. Reconnecting.'],
  ['the server has a notice', { connection: 'connected', city }, 'Ghost bus checks are paused.'],
])('explains what is happening when %s', (_, view, message) => {
  render(<LivePage store={{ getState: () => view, subscribe: () => () => {} } as unknown as LiveStore} />);
  expect(screen.getByRole('status').textContent).toBe(message);
});
