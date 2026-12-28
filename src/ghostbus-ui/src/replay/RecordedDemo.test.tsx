import { act, cleanup, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import type { BusMapProps } from '../map/BusMap';
import { aCity, aStore, NOW } from '../testData';
import { ReplayPage } from './ReplayPage';

// The build that plays the recording in the browser, without a server.
vi.mock('../shared/recorded', () => ({ isRecorded: true }));
const map = vi.hoisted(() => ({ props: null as unknown }));
vi.mock('../map/BusMap', () => ({
  BusMap: (props: unknown) => {
    map.props = props;
    return null;
  },
}));

const asked: string[] = [];
beforeEach(() => {
  asked.length = 0;
  vi.stubGlobal('matchMedia', () => ({ matches: false }));
  vi.stubGlobal('fetch', async (address: string) => {
    asked.push(address);
    return Response.json(
      address.includes('runs') ? [{ id: 'recording', date: '2026-12-23', from: NOW, to: NOW + 7200 }] : [],
    );
  });
});
afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

async function open() {
  render(
    <MemoryRouter>
      <ReplayPage store={aStore({ connection: 'connected', city: aCity() }).store} />
    </MemoryRouter>,
  );
  await act(() => new Promise((resolve) => setTimeout(resolve, 60)));
}

test('buses are moving as soon as it opens, five times as fast as real life', async () => {
  await open();
  expect(screen.getByRole<HTMLInputElement>('radio', { name: '5×' }).checked).toBe(true);
  expect(screen.getByRole('button', { name: 'Pause' })).toBeDefined();
  expect((map.props as BusMapProps).scene.frame()!.time).toBeGreaterThan(NOW);
});

test('it says what is shown, and that the results came from the application', async () => {
  await open();
  expect(screen.getByText('Recorded data, 23 December 2026')).toBeDefined();
  expect(screen.getByRole('link', { name: 'See the code on GitHub' }).getAttribute('href')).toBe(
    'https://github.com/kevinsudhir/GhostBus',
  );
});

test('it only links to pages that work without a server', async () => {
  await open();
  const links = screen.getAllByRole('link').map((link) => link.textContent);
  expect(links).toContain('Routes');
  expect(links).not.toContain('Now');
});

test('it only asks for files', async () => {
  await open();
  await vi.waitFor(() => expect(asked.some((address) => address.includes('positions'))).toBe(true));
  expect(asked.filter((address) => !/^data\/.*\.json$/.test(address))).toEqual([]);
});
