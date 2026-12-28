import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import type { BusMapProps } from '../map/BusMap';
import type { BusDetail, Departure } from '../shared/types';
import { aBus, aCity, aDeparture, aGhost, anAlert, aStop, aStore, NOW } from '../testData';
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
    ['recorded', 'Recorded data, 23 December 2026'],
    ['live', 'Live'],
  ] as const)('%s mode is labelled', (mode, label) => {
    open(connected(aCity({ mode })));
    expect(screen.getByText(label)).toBeDefined();
  });

  test('a recording has no date until its first data arrives', () => {
    open(connected(aCity({ mode: 'recorded', at: BEFORE_ANY_DATA, now: BEFORE_ANY_DATA })));
    expect(screen.getByText('Recorded data')).toBeDefined();
  });

  test('a recording shows its own time, and never says it was just updated', () => {
    open(connected(aCity({ mode: 'recorded' })), 12);
    expect(screen.getByText('Showing 08:20 on 23 December 2026')).toBeDefined();
    expect(screen.queryByText(/Updated/)).toBeNull();
  });

  test('before the first data, it only asks the visitor to wait', () => {
    open(connected(aCity({ at: BEFORE_ANY_DATA, now: BEFORE_ANY_DATA, notice: 'Getting the city ready.' })));
    expect(screen.getByRole('status').textContent).toBe('Getting the city ready.');
    expect(screen.queryByText(/0 buses/)).toBeNull();
    expect(screen.queryByText(/Updated/)).toBeNull();
    expect(screen.queryByText('Nothing unusual at the moment.')).toBeNull();
  });

  test('shows how old the data is', () => {
    open(connected(aCity({ mode: 'live' })), 12);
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

/** Answers each address that starts with one of these, and says that anything else does not exist. */
function serve(answers: Record<string, unknown>) {
  loadDetail.mockImplementation(async (address) => {
    const found = Object.keys(answers).find((start) => address.startsWith(start));
    return found === undefined ? new Response('', { status: 404 }) : Response.json(answers[found]);
  });
}

const noStops = { '/api/stops?': { total: 0, stops: [] } };
const searchBox = () => screen.getByRole<HTMLInputElement>('searchbox', { name: 'Find a route or bus stop' });

describe('searching for a route', () => {
  test('fades other routes and lists the buses on this one', async () => {
    serve(noStops);
    const buses = [aBus(), aBus({ id: 'bus2', route: 'X6', routeId: 'x6' })];
    const { user } = open(connected(aCity({ buses })));

    await user.type(searchBox(), ' x6 {Enter}');

    expect(mapProps().route).toBe('X6');
    expect(screen.getByText('1 bus on route X6.')).toBeDefined();
    await user.click(
      within(screen.getByRole('list', { name: 'Buses found' })).getByRole('button', { name: 'On time' }),
    );
    expect(mapProps().selection).toEqual({ kind: 'bus', id: 'bus2', from: 'list' });
  });

  test('says when nothing is found, and shows every route', async () => {
    serve(noStops);
    const { user } = open(connected(aCity({ buses: [aBus({ route: '1' })] })));
    await user.type(searchBox(), '49{Enter}');
    expect(await screen.findByText('No buses or bus stops found for “49”.')).toBeDefined();
    expect(mapProps().route).toBeNull();
  });

  test('can be cleared', async () => {
    serve(noStops);
    const { user } = open(connected(aCity({ buses: [aBus()] })));
    await user.type(searchBox(), '49{Enter}');
    await user.click(screen.getByRole('button', { name: 'Clear search' }));
    expect(mapProps().route).toBeNull();
    expect(searchBox().value).toBe('');
  });
});

describe('searching for a bus stop', () => {
  const stop = aStop();
  const twoStops = { total: 2, stops: [stop, aStop({ id: 's2', routes: ['1'], towards: 'Seacroft' })] };

  async function openStop(departures: Departure[], city = aCity({ buses: [aBus()] })) {
    serve({ '/api/stops?': twoStops, '/api/stops/s1': { stop, departures } });
    const page = open(connected(city));
    await page.user.type(searchBox(), 'corn & ex{Enter}');
    await page.user.click(await screen.findByRole('button', { name: /mostly towards Bramley/ }));
    return page;
  }

  const nextBuses = async () =>
    (await within(await screen.findByRole('list', { name: 'Next buses' })).findAllByRole('listitem')).map(
      (item) => item.textContent,
    );

  test('tells apart stops with the same name', async () => {
    serve({ '/api/stops?': twoStops });
    const { user } = open(connected());
    await user.type(searchBox(), 'corn & ex{Enter}');

    expect(await screen.findByText('2 bus stops found.')).toBeDefined();
    expect(loadDetail).toHaveBeenCalledWith('/api/stops?search=corn%20%26%20ex');
    expect(
      within(screen.getByRole('list', { name: 'Bus stops found' }))
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Corn ExchangeRoutes 49, X6, mostly towards Bramley', 'Corn ExchangeRoute 1, mostly towards Seacroft']);
  });

  test('says when only some are listed', async () => {
    serve({ '/api/stops?': { total: 40, stops: [stop] } });
    const { user } = open(connected());
    await user.type(searchBox(), 'c{Enter}');
    expect(await screen.findByText('40 bus stops found. Showing 1.')).toBeDefined();
  });

  test('says when the search does not work', async () => {
    serve({});
    const { user } = open(connected());
    await user.type(searchBox(), 'corn{Enter}');
    expect(await screen.findByText('Bus stops could not be searched. Try again.')).toBeDefined();
  });

  test('marks the stop and lists its next buses, with late and missing ones explained', async () => {
    const due = NOW + 5 * 60;
    await openStop([
      aDeparture(),
      aDeparture({ tripId: 'late', route: '1', expected: due + 6 * 60, status: 'late', busId: 'bus2' }),
      aDeparture({ tripId: 'ghost', route: '2', expected: null, status: null, busId: null, alertId: 'ghost:1' }),
      aDeparture({ tripId: 'later', route: '3', expected: null, status: null, busId: null }),
    ]);

    expect(mapProps().stop).toEqual(stop);
    expect(await nextBuses()).toEqual([
      '49 to BramleyOn time08:25',
      '1 to Bramley6 min late, due 08:2508:31',
      '2 to BramleyNo sign of this bus08:25',
      '3 to BramleyTimetabled time08:25',
    ]);
    // A bus that nobody has seen yet is not on the map, so there is nothing to open.
    expect(within(screen.getByRole('list', { name: 'Next buses' })).getAllByRole('button')).toHaveLength(3);
  });

  test('looks again after each update', async () => {
    const { show } = await openStop([aDeparture()]);
    await nextBuses();
    serve({ '/api/stops/s1': { stop, departures: [aDeparture({ route: '7' })] } });
    show(connected(aCity({ at: NOW + 20 })));
    expect(await screen.findByText('7 to Bramley')).toBeDefined();
  });

  test('says when there are no buses soon', async () => {
    await openStop([]);
    expect(await screen.findByText('No buses in the next hour.')).toBeDefined();
  });

  test('opens a bus and comes back, taking the keyboard along', async () => {
    const { user } = await openStop([aDeparture()]);
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: 'Corn Exchange' }));

    await user.click(await screen.findByRole('button', { name: /49 to Bramley/ }));
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: 'Bus on route 49' }));

    await user.click(screen.getByRole('button', { name: 'Back to Corn Exchange' }));
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: 'Corn Exchange' }));

    await user.click(screen.getByRole('button', { name: 'Back to search results' }));
    expect(mapProps().stop).toBeNull();
    expect(screen.getByRole('list', { name: 'Bus stops found' })).toBeDefined();
  });

  test('explains a missing bus and comes back', async () => {
    const missing = aDeparture({ expected: null, status: null, busId: null, alertId: 'ghost:1' });
    const { user } = await openStop([missing], aCity({ alerts: [aGhost()] }));

    await user.click(await screen.findByRole('button', { name: /No sign of this bus/ }));
    expect(mapProps().selection).toEqual({ kind: 'alert', id: 'ghost:1', from: 'list' });
    expect(screen.getByText(/No bus has been matched to this trip/)).toBeDefined();

    await user.click(screen.getByRole('button', { name: 'Back to Corn Exchange' }));
    expect(screen.getByRole('heading', { name: 'Next buses' })).toBeDefined();
  });

  test('a new search closes the stop without moving the keyboard', async () => {
    const { user } = await openStop([aDeparture()]);
    await user.clear(searchBox());
    await user.type(searchBox(), 'mill{Enter}');
    expect(mapProps().stop).toBeNull();
    expect(document.activeElement).toBe(searchBox());
  });
});

describe('key and filters', () => {
  const buses = [
    aBus({ id: 'a' }),
    aBus({ id: 'b', status: 'late', delaySec: 400 }),
    aBus({ id: 'c', status: 'late', delaySec: 400 }),
  ];

  test('explains every shape', () => {
    open(connected());
    const names = within(screen.getByRole('group', { name: 'Show on the map' }))
      .getAllByRole('checkbox', { checked: true })
      .map((box) => box.parentElement!.textContent);
    expect(names).toEqual(['On time', 'Early', 'Late', 'Very late', 'Possible ghost', 'Off route', 'Not matched']);
  });

  test('hides one kind and says how many are left', async () => {
    const { user } = open(connected(aCity({ buses })));
    await user.click(screen.getByRole('checkbox', { name: 'Late' }));
    expect(mapProps().hidden).toEqual(new Set(['late']));
    expect(screen.getByText('Filtered: showing 1 bus.')).toBeDefined();
    expect(screen.getByText('Key and filters (1 hidden)')).toBeDefined();

    await user.click(screen.getByRole('checkbox', { name: 'Late' }));
    expect(mapProps().hidden.size).toBe(0);
    expect(screen.queryByText(/Filtered/)).toBeNull();
  });

  test('one button leaves only late and missing buses, and then shows everything', async () => {
    const { user } = open(connected(aCity({ buses })));
    await user.click(screen.getByRole('button', { name: 'Only late and missing' }));
    expect(screen.getAllByRole('checkbox', { checked: true }).map((box) => box.parentElement!.textContent)).toEqual([
      'Late',
      'Very late',
      'Possible ghost',
    ]);

    await user.click(screen.getByRole('button', { name: 'Show everything' }));
    expect(mapProps().hidden.size).toBe(0);
  });
});

describe('buses as a list', () => {
  const buses = [
    aBus({ id: 'a', route: '10' }),
    aBus({ id: 'b', route: null, status: 'notMatched' }),
    aBus({ id: 'c', route: '2', status: 'late', delaySec: 400 }),
  ];
  const names = () =>
    within(screen.getByRole('list', { name: 'Buses on the map' }))
      .getAllByRole('button')
      .map((button) => button.textContent);

  test('holds everything on the map, in route order, and opens a bus with the keyboard', async () => {
    serve({});
    const { user } = open(connected(aCity({ buses })));
    await user.click(screen.getByText('Buses as a list (3)'));
    expect(names()).toEqual(['Route 26 min late', 'Route 10On time', 'Unknown routeNot matched to a timetable']);

    screen.getByRole('button', { name: /Route 2/ }).focus();
    await user.keyboard('{Enter}');
    expect(mapProps().selection).toEqual({ kind: 'bus', id: 'c', from: 'list' });
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: 'Bus on route 2' }));
  });

  test('follows the filters', async () => {
    const { user } = open(connected(aCity({ buses })));
    await user.click(screen.getByRole('button', { name: 'Only late and missing' }));
    await user.click(screen.getByText('Buses as a list (1)'));
    expect(names()).toEqual(['Route 26 min late']);
  });
});

test('the first Tab offers to skip the map', async () => {
  const { user } = open(connected());
  await user.tab();
  const link = screen.getByRole('link', { name: 'Skip the map' });
  expect(document.activeElement).toBe(link);
  expect(document.querySelector(link.getAttribute('href')!)).toBe(screen.getByRole('complementary'));
});
