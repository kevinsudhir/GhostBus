import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import type { BusMapProps } from '../map/BusMap';
import type { BusDetail } from '../shared/types';
import { aBus, aCity, aGhost, anAlert, aStore, NOW } from '../testData';
import { LivePage } from './LivePage';
import type { LiveView } from './liveStore';

// The map needs a real browser, so these tests look at what it is asked to show.
const map = vi.hoisted(() => ({ props: null as unknown }));
vi.mock('../map/BusMap', () => ({
  BusMap: (props: unknown) => {
    map.props = props;
    return null;
  },
}));
const mapProps = () => map.props as BusMapProps;

const loadDetail = vi.fn<(address: string) => Promise<Response>>();
beforeEach(() => vi.stubGlobal('fetch', loadDetail));
afterEach(() => {
  cleanup();
  loadDetail.mockReset();
  vi.unstubAllGlobals();
});

const BEFORE_ANY_DATA = -62_135_596_800; // The server's empty date
const connected = (city = aCity()): LiveView => ({ connection: 'connected', city });

function open(view: LiveView, secondsSince = 0) {
  const { store, show } = aStore(view, secondsSince);
  render(<LivePage store={store} />, { wrapper: MemoryRouter });
  return { user: userEvent.setup(), show: (next: LiveView) => act(() => show(next)) };
}

describe('status', () => {
  test('counts the buses, with very late buses included in late', () => {
    const buses = [
      aBus({ id: 'a' }),
      aBus({ id: 'b', status: 'late' }),
      aBus({ id: 'c', status: 'veryLate' }),
      aBus({ id: 'd', status: 'notMatched' }),
    ];
    open(connected(aCity({ buses, alerts: [aGhost(), anAlert()] })));
    expect(screen.getByText('4 buses · 2 late · 1 possible ghost')).toBeDefined();
  });

  test.each([
    ['recorded', 'Recorded data'],
    ['live', 'Live'],
  ] as const)('%s mode is labelled', (mode, label) => {
    open(connected(aCity({ mode })));
    expect(screen.getByText(label)).toBeDefined();
  });

  test('before the first data, it only asks the visitor to wait', () => {
    open(connected(aCity({ at: BEFORE_ANY_DATA, now: BEFORE_ANY_DATA, notice: 'Getting the city ready.' })));
    expect(screen.getByRole('status').textContent).toBe('Getting the city ready.');
    expect(screen.queryByText(/0 buses/)).toBeNull();
    expect(screen.queryByText(/Updated/)).toBeNull();
    expect(screen.queryByText('Nothing unusual at the moment.')).toBeNull();
  });

  test('shows how old the data is', () => {
    open(connected(), 12);
    expect(screen.getByText('Updated 12 seconds ago')).toBeDefined();
  });

  test.each<[string, LiveView, string]>([
    ['connecting for the first time', { connection: 'connecting', city: null }, 'Connecting to the buses.'],
    ['the connection is lost', { connection: 'connecting', city: aCity() }, 'Connection lost. Reconnecting.'],
    ['the server has a notice', connected(aCity({ notice: 'Checks are paused.' })), 'Checks are paused.'],
  ])('tells screen readers what is happening when %s', (_, view, message) => {
    open(view);
    expect(screen.getByRole('status').textContent).toBe(message);
  });
});

describe('alerts', () => {
  test('selecting one with the keyboard moves the map and shows the reason', async () => {
    const { user } = open(connected(aCity({ alerts: [aGhost()] })));

    screen.getByRole('button', { name: /Route 49, 08:12/ }).focus();
    await user.keyboard('{Enter}');

    expect(mapProps().selection).toEqual({ kind: 'alert', id: 'ghost:1', from: 'list' });
    expect(
      screen.getByText(
        'Due to start at 08:12. No bus has been matched to this trip. It may not have run, or its tracker may not be working.',
      ),
    ).toBeDefined();
  });

  test('selecting it again closes it', async () => {
    const { user } = open(connected(aCity({ alerts: [aGhost()] })));
    await user.click(screen.getByRole('button', { name: /Route 49/ }));
    await user.click(screen.getByRole('button', { name: /Route 49/ }));
    expect(mapProps().selection).toBeNull();
    expect(screen.queryByText(/Due to start/)).toBeNull();
  });

  test('possible ghosts come first, then the newest', () => {
    const alerts = [
      anAlert({ id: 'old', route: '1', raisedAt: NOW - 500 }),
      anAlert({ id: 'new', route: '2', raisedAt: NOW - 5 }),
      aGhost({ raisedAt: NOW - 900 }),
    ];
    open(connected(aCity({ alerts })));
    const names = within(screen.getByRole('list', { name: 'Alerts' }))
      .getAllByRole('button')
      .map((button) => button.textContent);
    expect(names).toEqual([
      expect.stringContaining('Route 49'),
      expect.stringContaining('Route 2'),
      expect.stringContaining('Route 1'),
    ]);
  });

  test('says when a selected alert has ended', async () => {
    const { user, show } = open(connected(aCity({ alerts: [aGhost()] })));
    await user.click(screen.getByRole('button', { name: /Route 49/ }));
    show(connected(aCity()));
    expect(screen.getByText('This alert has ended.')).toBeDefined();
  });

  test('says when there are none', () => {
    open(connected());
    expect(screen.getByText('Nothing unusual at the moment.')).toBeDefined();
  });
});

describe('bus details', () => {
  const bus = aBus({ status: 'late', delaySec: 400 });
  const detail: BusDetail = {
    bus,
    headsign: 'North Road',
    nextStops: [{ name: 'Mid Street', due: NOW + 60 }],
    trail: [[-1.55, 53.8, NOW - 30]],
  };

  const select = () => act(() => mapProps().onSelect({ kind: 'bus', id: 'bus1', from: 'map' }));

  test('shows the route, lateness, next stops and trail', async () => {
    loadDetail.mockImplementation(async () => Response.json(detail));
    open(connected(aCity({ buses: [bus] })));
    select();

    const panel = await screen.findByRole('region', { name: 'Bus on route 49' });
    expect(within(panel).getByText('6 min late')).toBeDefined();
    expect(await within(panel).findByText('to North Road')).toBeDefined();
    expect(within(panel).getByText('Mid Street').parentElement!.textContent).toContain('08:21');
    expect(mapProps().trail).toEqual(detail.trail);
    expect(loadDetail).toHaveBeenCalledWith('/api/buses/bus1');
  });

  test('says when the bus leaves the map', async () => {
    loadDetail.mockImplementation(async () => Response.json(detail));
    const { show } = open(connected(aCity({ buses: [bus] })));
    select();
    await screen.findByText('to North Road');
    show(connected(aCity()));
    expect(screen.getByText('This bus is no longer reporting.')).toBeDefined();
    expect(mapProps().trail).toEqual([]);
  });

  test('still shows what is known when the details cannot be loaded', async () => {
    loadDetail.mockRejectedValue(new Error('offline'));
    open(connected(aCity({ buses: [bus] })));
    select();
    await waitFor(() => expect(screen.getByText('The next stops could not be loaded.')).toBeDefined());
    expect(screen.getByText('6 min late')).toBeDefined();
  });

  test('closing it returns to the alerts', async () => {
    loadDetail.mockImplementation(async () => Response.json(detail));
    const { user } = open(connected(aCity({ buses: [bus] })));
    select();
    await user.click(screen.getByRole('button', { name: 'Back to alerts' }));
    expect(screen.getByRole('heading', { name: 'Alerts' })).toBeDefined();
    expect(mapProps().selection).toBeNull();
  });
});

describe('route search', () => {
  test('fades other routes and lists the buses on this one', async () => {
    const buses = [aBus(), aBus({ id: 'bus2', route: 'X6', routeId: 'x6' })];
    const { user } = open(connected(aCity({ buses })));

    await user.type(screen.getByRole('searchbox', { name: 'Find a route' }), ' x6 {Enter}');

    expect(mapProps().route).toBe('X6');
    expect(screen.getByText('1 bus on route X6')).toBeDefined();
    loadDetail.mockImplementation(async () => new Response('', { status: 404 }));
    await user.click(screen.getByRole('button', { name: /On time/ }));
    expect(mapProps().selection).toEqual({ kind: 'bus', id: 'bus2', from: 'list' });
  });

  test('says when no buses are found, and shows every route', async () => {
    const { user } = open(connected(aCity({ buses: [aBus({ route: '1' })] })));
    await user.type(screen.getByRole('searchbox'), '49{Enter}');
    expect(screen.getByText('No buses found on route 49.')).toBeDefined();
    expect(mapProps().route).toBeNull();
  });

  test('can be cleared', async () => {
    const { user } = open(connected(aCity({ buses: [aBus()] })));
    await user.type(screen.getByRole('searchbox'), '49{Enter}');
    await user.click(screen.getByRole('button', { name: 'Show all routes' }));
    expect(mapProps().route).toBeNull();
    expect((screen.getByRole('searchbox') as HTMLInputElement).value).toBe('');
  });
});

test('the legend explains every status', () => {
  open(connected());
  const legend = screen.getByRole('list', { name: 'What the shapes mean' });
  expect(
    within(legend)
      .getAllByRole('listitem')
      .map((item) => item.textContent),
  ).toEqual(['On time', 'Early', 'Late', 'Very late', 'Possible ghost', 'Off route', 'Not matched']);
});
