// What the server sends. Times are Unix seconds, and points are [longitude, latitude].

export type BusStatus = 'notMatched' | 'offRoute' | 'early' | 'onTime' | 'late' | 'veryLate';
export type AlertKind = 'possibleGhost' | 'bunching' | 'veryLate';
export type AlertOutcome = 'open' | 'resolved' | 'startedLate' | 'unclear' | 'noSignOfBus';

/** One known position of a bus. `along` is metres along its line, or null when it is not on a known route. */
export type Fix = { at: number; lat: number; lon: number; along: number | null; lineId: string | null };

export type Bus = Fix & {
  id: string;
  bearing: number | null;
  routeId: string | null;
  route: string | null;
  status: BusStatus;
  delaySec: number | null;
};

/** Where a missing bus should be: for each stop, the time it is due and its distance along the line in metres. */
export type GhostPath = { lineId: string; schedule: [due: number, metres: number][] };

export type Alert = {
  id: string;
  kind: AlertKind;
  routeId: string;
  route: string;
  message: string;
  lat: number;
  lon: number;
  raisedAt: number;
  closedAt: number | null;
  outcome: AlertOutcome;
  busIds: string[];
  ghost: GhostPath | null;
};

export type LiveUpdate = {
  seq: number;
  at: number;
  buses: Bus[];
  removed: string[];
  alerts: Alert[];
  notice: string | null;
};

/** The south-west corner, then the north-east corner. */
export type Bounds = [west: number, south: number, east: number, north: number];

export type LiveSnapshot = {
  seq: number;
  at: number;
  now: number;
  mode: 'live' | 'recorded';
  city: string;
  bounds: Bounds;
  buses: Bus[];
  recent: Record<string, Fix[]>;
  alerts: Alert[];
  notice: string | null;
};

/** The path of a route, with the distance along it at each point. */
export type Line = { id: string; points: [lon: number, lat: number][]; metres: number[] };

export type NextStop = { name: string; due: number };

/** `trail` is where the bus has been, with the time at each point. */
export type BusDetail = {
  bus: Bus;
  headsign: string | null;
  nextStops: NextStop[];
  trail: TrailPoint[];
};
export type TrailPoint = [lon: number, lat: number, at: number];

/** `towards` is where most of its buses go, because both sides of a street often have the same stop name. */
export type Stop = { id: string; name: string; lat: number; lon: number; routes: string[]; towards: string };

/** `total` can be more than the number of stops listed. */
export type StopSearch = { total: number; stops: Stop[] };

/** A bus due to leave a stop. `expected` is null when there is no bus to judge by. */
export type Departure = {
  tripId: string;
  route: string;
  headsign: string;
  due: number;
  expected: number | null;
  busId: string | null;
  status: BusStatus | null;
  alertId: string | null;
};
export type StopBoard = { stop: Stop; departures: Departure[] };

/** What the visitor is looking at. The map moves to it only when it was chosen from a list. */
export type Selection = { kind: 'bus' | 'alert'; id: string; from: 'list' | 'map' };

/** A finished day that can be watched again. */
export type ReplayRun = { id: string; date: string; from: number; to: number };

/** Part of a bus's day on one route. */
export type ReplaySeries = {
  id: string;
  route: string | null;
  lineId: string | null;
  points: [at: number, lat: number, lon: number, along: number | null, status: BusStatus][];
};

export type ProblemRoute = { routeId: string; route: string; ghosts: number; onTimeShare: number | null };
export type ProblemRoutes = { date: string | null; dates: string[]; routes: ProblemRoute[] };

/** The middle delay during a quarter of an hour, or null when no bus reported. */
export type DelayQuarter = { at: number; medianDelaySec: number | null };

export type RouteDay = {
  routeId: string;
  route: string;
  date: string;
  /** From 0 to 1, or null when there were too few updates to be fair. */
  onTimeShare: number | null;
  unclearTrips: number;
  quarters: DelayQuarter[];
  ghosts: { due: number; result: 'possibleGhost' | 'noSignOfBus' }[];
  bunching: { from: number; to: number | null }[];
};
