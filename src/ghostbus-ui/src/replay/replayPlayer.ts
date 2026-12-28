import type { Scene } from '../map/scene';
import type { Alert, ReplayRun } from '../shared/types';
import { ReplayClock } from './replayClock';
import { createReplayLoader } from './replayLoader';

export const speeds = [1, 5, 20, 60] as const;
export type Speed = (typeof speeds)[number];

const TICK_MS = 250;

export type PlayerState = { time: number; isPlaying: boolean; isWaiting: boolean; speed: number };

type Options = { startPlaying: boolean; speed?: Speed; loops?: boolean };

/** Plays one finished day. Each visitor has their own. */
export function createReplayPlayer(
  run: ReplayRun,
  alerts: readonly Alert[],
  { startPlaying, speed = 20, loops = false }: Options,
) {
  const clock = new ReplayClock(run.from, run.to, speed, loops);
  const loader = createReplayLoader(run);
  const listeners = new Set<() => void>();
  let state: PlayerState = { time: run.from, isPlaying: startPlaying, isWaiting: true, speed: clock.speed };

  function readTime(): number {
    const now = seconds();
    const time = clock.time(now);
    loader.prepare(time);
    clock.setWaiting(!loader.isReady(time), now);
    return time;
  }

  function update() {
    const time = readTime();
    state = { time, isPlaying: clock.isPlaying, isWaiting: !loader.isReady(time), speed: clock.speed };
    listeners.forEach((listener) => listener());
  }

  function change(action: (now: number) => void) {
    action(seconds());
    update();
  }

  function subscribe(listener: () => void) {
    listeners.add(listener);
    return () => void listeners.delete(listener);
  }

  const scene: Scene = {
    subscribe,
    frame() {
      const time = readTime();
      return { time, now: time, buses: loader.busesAt(time), alerts: alertsAt(alerts, time) };
    },
  };

  return {
    scene,
    subscribe,
    getState: () => state,
    play: () => change((now) => clock.play(now)),
    pause: () => change((now) => clock.pause(now)),
    setSpeed: (chosen: Speed) => change((now) => clock.setSpeed(chosen, now)),
    seek: (time: number) => change((now) => clock.seek(time, now)),

    /** Runs until the returned function is called. */
    start() {
      if (startPlaying) {
        clock.play(seconds());
      }
      const timer = setInterval(update, TICK_MS);
      return () => clearInterval(timer);
    },
  };
}

export type ReplayPlayer = ReturnType<typeof createReplayPlayer>;

export function alertsAt(alerts: readonly Alert[], time: number): Alert[] {
  return alerts.filter(({ raisedAt, closedAt }) => raisedAt <= time && (closedAt === null || closedAt > time));
}

function seconds(): number {
  return performance.now() / 1000;
}
