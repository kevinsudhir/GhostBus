import { ghostLook, type Look, statusLooks } from './statuses';
import type { BusStatus } from './types';

/** Everything on the map that can be shown or hidden. */
export type Shown = BusStatus | 'possibleGhost';

export const shownLooks: readonly [Shown, Look][] = [
  ['onTime', statusLooks.onTime],
  ['early', statusLooks.early],
  ['late', statusLooks.late],
  ['veryLate', statusLooks.veryLate],
  ['possibleGhost', ghostLook],
  ['offRoute', statusLooks.offRoute],
  ['notMatched', statusLooks.notMatched],
];

export const nothingHidden: ReadonlySet<Shown> = new Set();

/** Leaves the late, very late and missing buses. */
export const allButProblems: ReadonlySet<Shown> = new Set<Shown>(['onTime', 'early', 'offRoute', 'notMatched']);
