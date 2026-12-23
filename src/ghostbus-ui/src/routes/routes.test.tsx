import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, describe, expect, test, vi } from 'vitest';
import type { ProblemRoutes, RouteDay } from '../shared/types';
import { aCity, aStore, NOW } from '../testData';
import { ProblemRoutesPage } from './ProblemRoutesPage';
import { RoutePage } from './RoutePage';

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const day: RouteDay = {
  routeId: 'r 49',
  route: '49',
  date: '2026-12-23',
  onTimeShare: 0.864,
  unclearTrips: 2,
  quarters: [
    { at: NOW, medianDelaySec: 130 },
    { at: NOW + 900, medianDelaySec: null },
    { at: NOW + 1800, medianDelaySec: -90 },
  ],
  ghosts: [{ due: NOW, result: 'noSignOfBus' }],
  bunching: [{ from: NOW, to: NOW + 420 }],
};
const problems: ProblemRoutes = {
  date: '2026-12-23',
  dates: ['2026-12-23', '2026-12-22'],
  routes: [
    { routeId: 'r 49', route: '49', ghosts: 2, onTimeShare: 0.5 },
    { routeId: 'x', route: 'X6', ghosts: 1, onTimeShare: null },
  ],
};

function open(address: string, answer: unknown, status = 200) {
  const load = vi.fn<(url: string) => Promise<Response>>(async () => Response.json(answer, { status }));
  vi.stubGlobal('fetch', load);
  const { store } = aStore({ connection: 'connected', city: aCity() });
  render(
    <MemoryRouter initialEntries={[address]}>
      <Routes>
        <Route path="/routes" element={<ProblemRoutesPage store={store} />} />
        <Route path="/routes/:routeId/:date" element={<RoutePage store={store} />} />
      </Routes>
    </MemoryRouter>,
  );
  return { load, user: userEvent.setup() };
}

describe('routes with most problems', () => {
  test('are listed with links to each route on that day', async () => {
    const { load } = open('/routes', problems);
    const link = await screen.findByRole('link', { name: 'Route 49' });
    expect(link.getAttribute('href')).toBe('/routes/r%2049/2026-12-23');
    const rows = screen.getAllByRole('row').map((row) => row.textContent);
    expect(rows.slice(1)).toEqual(['Route 49250%', 'Route X61Not enough data']);
    expect(load).toHaveBeenCalledWith('/api/routes/problems');
  });

  test('can be shown for another day', async () => {
    const { load, user } = open('/routes', problems);
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Day' }), 'Tuesday 22 December 2026');
    expect(load).toHaveBeenLastCalledWith('/api/routes/problems?date=2026-12-22');
  });

  test('explains when no day is ready', async () => {
    open('/routes', { date: null, dates: [], routes: [] });
    expect(
      await screen.findByText('Nothing to show yet. The first results appear after 15 minutes of data.'),
    ).toBeDefined();
  });
});

describe('a route on one day', () => {
  const address = '/routes/r%2049/2026-12-23';

  test('shows the on-time share, ghosts, unclear trips and bunching', async () => {
    const { load } = open(address, day);
    expect(await screen.findByRole('heading', { name: 'Route 49' })).toBeDefined();
    expect(load).toHaveBeenCalledWith('/api/routes/r%2049/days/2026-12-23');
    expect(screen.getByText('86%').parentElement!.textContent).toContain('on time');
    expect(within(screen.getByRole('list', { name: 'Possible ghost buses' })).getByRole('listitem').textContent).toBe(
      'Due 08:20No sign of a bus for the whole trip',
    );
    expect(screen.getByText('2 trips were unclear, so they are not counted as ghosts.')).toBeDefined();
    expect(within(screen.getByRole('list', { name: 'Buses running together' })).getByRole('listitem').textContent).toBe(
      '08:20 to 08:27',
    );
  });

  test('never shows 0% when there is not enough data', async () => {
    open(address, { ...day, onTimeShare: null });
    expect(await screen.findByText('Not enough data')).toBeDefined();
    expect(screen.queryByText('0%')).toBeNull();
  });

  test('the chart has a table with the same values', async () => {
    open(address, day);
    const table = await screen.findByRole('table', { name: 'Middle delay for each quarter of an hour' });
    expect(
      within(table)
        .getAllByRole('row')
        .slice(1)
        .map((row) => row.textContent),
    ).toEqual(['08:202.2 min late', '08:35No buses reported', '08:501.5 min early']);
  });

  test('the chart scale uses round numbers and always includes zero', async () => {
    open(address, { ...day, quarters: [{ at: NOW, medianDelaySec: 1980 }] });
    await screen.findByRole('heading', { name: 'Route 49' });
    const labels = [...document.querySelectorAll('.gridline')].map((line) => line.textContent);
    expect(labels).toEqual(['0 min', '10', '20', '30']);
  });

  test('says so when nothing went wrong', async () => {
    open(address, { ...day, ghosts: [], bunching: [], unclearTrips: 0 });
    expect(await screen.findByText('No possible ghosts on this day.')).toBeDefined();
    expect(screen.getByText('No buses were bunched on this day.')).toBeDefined();
  });

  test('explains when there is no such day', async () => {
    open(address, {}, 404);
    expect(await screen.findByText('There are no results for this route on this day.')).toBeDefined();
  });
});
