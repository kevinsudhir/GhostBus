import type { BusStatus } from './types';

const ukClock = new Intl.DateTimeFormat('en-GB', { timeZone: 'Europe/London', hour: '2-digit', minute: '2-digit' });

export function ukTime(unixSeconds: number): string {
  return ukClock.format(unixSeconds * 1000);
}

const ukDates = new Intl.DateTimeFormat('en-GB', {
  timeZone: 'Europe/London',
  day: 'numeric',
  month: 'long',
  year: 'numeric',
});

export function ukDate(unixSeconds: number): string {
  return ukDates.format(unixSeconds * 1000);
}

const longDates = new Intl.DateTimeFormat('en-GB', {
  timeZone: 'UTC',
  weekday: 'long',
  day: 'numeric',
  month: 'long',
  year: 'numeric',
});

/** A date such as 2026-12-23. */
export function longDate(date: string): string {
  return longDates.format(new Date(date)).replace(',', '');
}

/** A share from 0 to 1. Too little data is never shown as 0%. */
export function percent(share: number | null): string {
  return share === null ? 'Not enough data' : `${Math.round(share * 100)}%`;
}

export function count(amount: number, one: string, many = `${one}s`): string {
  return `${amount} ${amount === 1 ? one : many}`;
}

const ROUTES_NAMED = 6;

/** Busy stops have dozens of routes, and naming them all would hide the stop's name. */
export function listRoutes(routes: readonly string[]): string {
  const others = routes.length - ROUTES_NAMED;
  const named = routes.slice(0, ROUTES_NAMED).join(', ');
  return `${routes.length === 1 ? 'Route' : 'Routes'} ${named}${others > 0 ? ` and ${others} more` : ''}`;
}

export function describeDelay(status: BusStatus, delaySec: number | null): string {
  if (status === 'notMatched') {
    return 'Not matched to a timetable';
  }
  if (status === 'offRoute' || delaySec === null) {
    return 'Away from its route';
  }
  if (status === 'onTime') {
    return 'On time';
  }
  return `${Math.floor(Math.abs(delaySec) / 60)} min ${delaySec < 0 ? 'early' : 'late'}`;
}

export function describeAge(seconds: number): string {
  if (seconds < 1) {
    return 'Updated just now';
  }
  const age =
    seconds < 60
      ? count(Math.floor(seconds), 'second')
      : seconds < 3600
        ? count(Math.floor(seconds / 60), 'minute')
        : count(Math.floor(seconds / 3600), 'hour');
  return `Updated ${age} ago`;
}
