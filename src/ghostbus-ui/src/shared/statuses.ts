import type { BusStatus } from './types';

export type Look = { label: string; colour: string; path: string };

/**
 * Every status has its own shape, so nothing depends on seeing colours. Paths are drawn around (0, 0)
 * and used by both the map and the legend.
 */
export const statusLooks: Record<BusStatus, Look> = {
  onTime: { label: 'On time', colour: '#35d0ba', path: 'M-6.5 0a6.5 6.5 0 1 0 13 0a6.5 6.5 0 1 0 -13 0Z' },
  early: { label: 'Early', colour: '#6db3ff', path: 'M0 -8L8 6L-8 6Z' },
  late: { label: 'Late', colour: '#ffb52e', path: 'M0 -9L9 0L0 9L-9 0Z' },
  veryLate: { label: 'Very late', colour: '#ff5d52', path: 'M-6.5 -6.5H6.5V6.5H-6.5Z' },
  offRoute: {
    label: 'Off route',
    colour: '#c08cff',
    path: 'M-7.3 -4L-4 -7.3L0 -3.3L4 -7.3L7.3 -4L3.3 0L7.3 4L4 7.3L0 3.3L-4 7.3L-7.3 4L-3.3 0Z',
  },
  notMatched: { label: 'Not matched', colour: '#93a39b', path: 'M-3.2 0a3.2 3.2 0 1 0 6.4 0a3.2 3.2 0 1 0 -6.4 0Z' },
};

export const ghostLook: Look = {
  label: 'Possible ghost',
  colour: '#ffffff',
  path: 'M-9 0a9 9 0 1 0 18 0a9 9 0 1 0 -18 0Z',
};
