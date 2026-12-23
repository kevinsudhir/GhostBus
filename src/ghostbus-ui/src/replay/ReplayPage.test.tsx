import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest';
import type { BusMapProps } from '../map/BusMap';
import type { ReplayRun } from '../shared/types';
import { aCity, aGhost, anAlert, aStore, NOW } from '../testData';
import { ReplayPage } from './ReplayPage';

const map = vi.hoisted(() => ({ props: null as unknown }));
vi.mock('../map/BusMap', () => ({
  BusMap: (props: unknown) => {
    map.props = props;
    return null;
  },
}));
const frame = () => (map.props as BusMapProps).scene.frame()!;

const run: ReplayRun = { id: 'run', date: '2026-12-23', from: NOW, to: NOW + 7200 };
let answers: Record<string, unknown>;

beforeEach(() => {
  answers = {
    runs: [run],
    alerts: [aGhost({ raisedAt: NOW + 600, closedAt: NOW + 900 }), anAlert({ raisedAt: NOW - 60 })],
  };
  vi.stubGlobal('fetch', async (address: string) => {
    const name = /\/(runs|alerts|positions)/.exec(address)![1]!;
    return name === 'positions' ? Response.json([]) : Response.json(answers[name]);
  });
});
afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

async function open() {
  const { store } = aStore({ connection: 'connected', city: aCity() });
  const { container } = render(
    <MemoryRouter>
      <ReplayPage store={store} />
    </MemoryRouter>,
  );
  await act(() => new Promise((resolve) => setTimeout(resolve, 20)));
  return { user: userEvent.setup(), container };
}

const slider = () => screen.getByRole<HTMLInputElement>('slider', { name: 'Time' });

describe('replay', () => {
  test('opens at the start of the newest day, at 20x', async () => {
    await open();
    expect(screen.getByRole<HTMLInputElement>('radio', { name: '20×' }).checked).toBe(true);
    expect(slider().getAttribute('aria-valuetext')).toBe('08:20');
    expect(screen.getByText('Wednesday 23 December 2026')).toBeDefined();
  });

  test('one step of the timeline is a minute, which is what the arrow keys move', async () => {
    await open();
    expect(slider().step).toBe('60');
    fireEvent.change(slider(), { target: { value: String(NOW + 660) } });
    expect(slider().getAttribute('aria-valuetext')).toBe('08:31');
    expect(Math.floor(frame().time)).toBe(NOW + 660);
  });

  test('marks alerts on the timeline', async () => {
    const { container } = await open();
    const marks = [...container.querySelectorAll<HTMLElement>('.mark')];
    expect(marks.map((mark) => mark.style.left)).toEqual(['8.33%']); // One was raised before the recording opens.
  });

  test('shows only the alerts that were open at the time', async () => {
    await open();
    expect(screen.queryByRole('button', { name: /Route 49/ })).toBeNull();
    expect(screen.getByRole('button', { name: /Route 16/ })).toBeDefined();
    fireEvent.change(slider(), { target: { value: String(NOW + 660) } });
    expect(screen.getByRole('button', { name: /Route 49/ })).toBeDefined();
    expect([...frame().alerts].map((alert) => alert.id)).toEqual(['ghost:1', 'late:1']);
    fireEvent.change(slider(), { target: { value: String(NOW + 960) } });
    expect(screen.queryByRole('button', { name: /Route 49/ })).toBeNull();
  });

  test('can be paused and played', async () => {
    const { user } = await open();
    await user.click(screen.getByRole('button', { name: 'Pause' }));
    const time = frame().time;
    await act(() => new Promise((resolve) => setTimeout(resolve, 60)));
    expect(frame().time).toBe(time);
    await user.click(screen.getByRole('button', { name: 'Play' }));
    expect(screen.getByRole('button', { name: 'Pause' })).toBeDefined();
  });

  test('explains when there is nothing to replay', async () => {
    answers.runs = [];
    await open();
    expect(screen.getByText('There is no finished day to replay yet.')).toBeDefined();
  });

  test('explains when it cannot be loaded', async () => {
    vi.stubGlobal('fetch', async () => new Response('', { status: 500 }));
    await open();
    expect(screen.getByText('The replay could not be loaded. Refresh the page to try again.')).toBeDefined();
  });
});
