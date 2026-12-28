import { useEffect, useMemo, useState, useSyncExternalStore } from 'react';
import { AlertPanel } from '../live/AlertPanel';
import { Legend } from '../live/Legend';
import type { LiveStore } from '../live/liveStore';
import { Shape } from '../live/Shape';
import { BusMap } from '../map/BusMap';
import { longDate, ukDate, ukTime } from '../shared/format';
import { nothingHidden, type Shown } from '../shared/filter';
import { PageHeader } from '../shared/PageHeader';
import { isRecorded } from '../shared/recorded';
import { SkipLink } from '../shared/SkipLink';
import { statusLooks } from '../shared/statuses';
import type { Alert, Bounds, ReplayRun, Selection } from '../shared/types';
import { useLoaded } from '../shared/useLoaded';
import { alertsAt, createReplayPlayer, type ReplayPlayer, speeds } from './replayPlayer';
import { Timeline } from './Timeline';

const noTrail: never[] = [];

export function ReplayPage({ store }: { store: LiveStore }) {
  const { city } = useSyncExternalStore(store.subscribe, store.getState);
  const runs = useLoaded<ReplayRun[]>('/api/replay/runs');
  const [chosenId, setChosenId] = useState<string | null>(null);

  const days = runs.state === 'ready' ? runs.value : [];
  const run = days.find(({ id }) => id === chosenId) ?? days[0];
  const alerts = useLoaded<Alert[]>(run ? `/api/replay/${run.id}/alerts` : null);

  if (city && run && alerts.state === 'ready') {
    return (
      <Replay
        key={run.id}
        cityName={city.city}
        bounds={city.bounds}
        run={run}
        alerts={alerts.value}
        days={days}
        onChooseDay={setChosenId}
      />
    );
  }

  const hasFailed = runs.state === 'failed' || alerts.state === 'failed';
  const isEmpty = runs.state === 'ready' && days.length === 0;
  return (
    <main className="message-page">
      <PageHeader title={city?.city ?? 'GhostBus'} subtitle="Replay" />
      <output>
        {hasFailed
          ? 'The replay could not be loaded. Refresh the page to try again.'
          : isEmpty
            ? 'There is no finished day to replay yet.'
            : 'Loading the replay.'}
      </output>
    </main>
  );
}

function AboutDemo() {
  return (
    <p className="quiet">
      GhostBus, a .NET application, worked out these results from real bus data. This page plays them back.{' '}
      <a href="https://github.com/kevinsudhir/GhostBus">See the code on GitHub</a>
    </p>
  );
}

type ReplayProps = {
  cityName: string;
  bounds: Bounds;
  run: ReplayRun;
  alerts: readonly Alert[];
  days: readonly ReplayRun[];
  onChooseDay: (id: string) => void;
};

function Replay({ cityName, bounds, run, alerts, days, onChooseDay }: ReplayProps) {
  const [player] = useState(() =>
    createReplayPlayer(run, alerts, {
      startPlaying: !matchMedia('(prefers-reduced-motion: reduce)').matches,
      ...(isRecorded && { speed: 5, loops: true }),
    }),
  );
  useEffect(() => player.start(), [player]);
  const { time, isWaiting } = useSyncExternalStore(player.subscribe, player.getState);
  const [selection, setSelection] = useState<Selection | null>(null);
  const [hidden, setHidden] = useState<ReadonlySet<Shown>>(nothingHidden);
  const current = useMemo(() => alertsAt(alerts, time), [alerts, time]);

  return (
    <main className="page">
      <SkipLink />
      <div className="map-area">
        <BusMap
          scene={player.scene}
          bounds={bounds}
          route={null}
          selection={selection}
          hidden={hidden}
          stop={null}
          trail={noTrail}
          onSelect={setSelection}
        />
        <PageHeader title={cityName} subtitle={isRecorded ? `Recorded data, ${ukDate(run.from)}` : 'Replay'} />
        <Legend hidden={hidden} onChange={setHidden} />
      </div>
      <aside className="panel" id="panel" tabIndex={-1} aria-label="Replay controls and alerts">
        <div>
          {days.length > 1 ? (
            <select aria-label="Day" value={run.id} onChange={(event) => onChooseDay(event.target.value)}>
              {days.map(({ id, date }) => (
                <option key={id} value={id}>
                  {longDate(date)}
                </option>
              ))}
            </select>
          ) : (
            <p>{longDate(run.date)}</p>
          )}
          <p className="clock">{ukTime(time)}</p>
          <p className="quiet">{isWaiting ? 'Loading buses.' : 'Recorded data'}</p>
        </div>
        <Controls player={player} run={run} alerts={alerts} />
        {selection?.kind === 'bus' && <SelectedBus player={player} id={selection.id} />}
        <AlertPanel
          alerts={current}
          selectedId={selection?.kind === 'alert' ? selection.id : null}
          onSelect={(alert) => setSelection(alert && { kind: 'alert', id: alert.id, from: 'list' })}
          empty="Nothing unusual at this time."
        />
        {isRecorded && <AboutDemo />}
      </aside>
    </main>
  );
}

function Controls({ player, run, alerts }: { player: ReplayPlayer; run: ReplayRun; alerts: readonly Alert[] }) {
  const { time, isPlaying, speed } = useSyncExternalStore(player.subscribe, player.getState);
  return (
    <div className="controls">
      <div className="buttons">
        <button type="button" className="primary" onClick={isPlaying ? player.pause : player.play}>
          {isPlaying ? 'Pause' : 'Play'}
        </button>
        <fieldset className="speeds">
          <legend>Speed</legend>
          {speeds.map((option) => (
            <label key={option}>
              <input type="radio" name="speed" checked={speed === option} onChange={() => player.setSpeed(option)} />
              {option}×
            </label>
          ))}
        </fieldset>
      </div>
      <Timeline from={run.from} to={run.to} time={time} alerts={alerts} onSeek={player.seek} />
    </div>
  );
}

function SelectedBus({ player, id }: { player: ReplayPlayer; id: string }) {
  const bus = [...(player.scene.frame()?.buses ?? [])].find((candidate) => candidate.id === id);
  if (!bus) {
    return <p>This bus is not on the map at this time.</p>;
  }
  const look = statusLooks[bus.status];
  return (
    <section aria-label="Selected bus">
      <h2>{bus.route === null ? 'Bus' : `Bus on route ${bus.route}`}</h2>
      <p className="bus-status">
        <Shape look={look} />
        <span>{look.label}</span>
      </p>
    </section>
  );
}
