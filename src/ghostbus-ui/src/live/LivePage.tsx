import { useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { BusMap } from '../map/BusMap';
import { liveScene } from '../map/scene';
import { nothingHidden, type Shown } from '../shared/filter';
import { ukDate } from '../shared/format';
import { PageHeader } from '../shared/PageHeader';
import { SkipLink } from '../shared/SkipLink';
import type { BusDetail, Selection, Stop, StopSearch } from '../shared/types';
import { useLoaded } from '../shared/useLoaded';
import { useRefreshed } from '../shared/useRefreshed';
import { AlertPanel } from './AlertPanel';
import { BusList } from './BusList';
import { BusPanel } from './BusPanel';
import { Legend } from './Legend';
import type { LiveState } from './liveState';
import type { LiveStore, LiveView } from './liveStore';
import { Search } from './Search';
import { StatusBar } from './StatusBar';
import { StopPanel } from './StopPanel';

const noTrail: never[] = [];

export function LivePage({ store }: { store: LiveStore }) {
  const view = useSyncExternalStore(store.subscribe, store.getState);
  const scene = useMemo(() => liveScene(store), [store]);
  const [searched, setSearched] = useState<string | null>(null);
  const [stop, setStop] = useState<Stop | null>(null);
  const [selection, setSelection] = useState<Selection | null>(null);
  const [hidden, setHidden] = useState<ReadonlySet<Shown>>(nothingHidden);

  const { city } = view;
  const hasData = city !== null && city.at > 0; // Until the first update, the server sends an empty date.
  const buses = [...(city?.buses.values() ?? [])];
  const busId = selection?.kind === 'bus' ? selection.id : null;
  const bus = busId === null ? undefined : city?.buses.get(busId);
  const detail = useRefreshed<BusDetail>(busId === null ? null : `/api/buses/${encodeURIComponent(busId)}`, bus?.at);

  const stops = useLoaded<StopSearch>(searched === null ? null : `/api/stops?search=${encodeURIComponent(searched)}`);
  const found = searched === null ? [] : buses.filter((b) => isRoute(b.route, searched));
  const shown = buses.filter(({ status }) => !hidden.has(status));

  // What was pressed often disappears, so the keyboard and screen reader are taken to what opened instead.
  const details = useRef<HTMLDivElement>(null);
  const isFocusNeeded = useRef(false);
  useEffect(() => {
    if (isFocusNeeded.current) {
      isFocusNeeded.current = false;
      details.current?.querySelector('h2')?.focus();
    }
  });

  function open(chosen: Pick<Selection, 'kind' | 'id'> | null) {
    isFocusNeeded.current = true;
    setSelection(chosen && { ...chosen, from: 'list' });
  }

  function openStop(chosen: Stop | null) {
    open(null);
    setStop(chosen);
  }

  function search(text: string | null) {
    setSearched(text);
    setStop(null);
  }

  return (
    <main className="page">
      <SkipLink />
      <div className="map-area">
        {city && (
          <BusMap
            scene={scene}
            bounds={city.bounds}
            route={found[0]?.route ?? null}
            selection={selection}
            hidden={hidden}
            stop={stop}
            trail={bus && detail.value ? detail.value.trail : noTrail}
            onSelect={setSelection}
          />
        )}
        <PageHeader title={city?.city ?? 'GhostBus'} subtitle={city ? describeSource(city) : undefined} />
        <Legend hidden={hidden} onChange={setHidden} />
      </div>
      <aside className="panel" id="panel" tabIndex={-1} aria-label="Buses and alerts">
        {hasData && (
          <StatusBar city={city} serverTime={store.serverTime} shown={hidden.size > 0 ? shown.length : null} />
        )}
        <output className="notice">{noticeFor(view)}</output>
        {hasData && (
          <>
            <Search
              searched={searched}
              buses={found}
              stops={stops}
              isListHidden={stop !== null}
              onSearch={search}
              onSelectBus={({ id }) => open({ kind: 'bus', id })}
              onSelectStop={openStop}
            />
            <div ref={details}>
              {busId !== null ? (
                <BusPanel
                  bus={bus}
                  detail={detail.value}
                  hasFailed={detail.hasFailed}
                  backTo={stop?.name ?? 'alerts'}
                  onClose={() => open(null)}
                />
              ) : stop !== null && selection === null ? (
                <StopPanel
                  stop={stop}
                  updatedAt={city.at}
                  backTo="search results"
                  onSelect={open}
                  onClose={() => openStop(null)}
                />
              ) : (
                <>
                  {stop !== null && (
                    <button type="button" className="link" onClick={() => open(null)}>
                      Back to {stop.name}
                    </button>
                  )}
                  <AlertPanel
                    alerts={[...city.alerts.values()]}
                    selectedId={selection?.id ?? null}
                    onSelect={(alert) => setSelection(alert && { kind: 'alert', id: alert.id, from: 'list' })}
                  />
                </>
              )}
            </div>
            <BusList buses={shown} onSelect={({ id }) => open({ kind: 'bus', id })} />
          </>
        )}
      </aside>
    </main>
  );
}

function isRoute(route: string | null, searched: string): boolean {
  return route?.toLowerCase() === searched.toLowerCase();
}

function describeSource({ mode, at }: LiveState): string {
  if (mode === 'live') {
    return 'Live';
  }
  return at > 0 ? `Recorded data, ${ukDate(at)}` : 'Recorded data';
}

function noticeFor({ connection, city }: LiveView): string | null {
  if (connection === 'connected') {
    return city?.notice ?? null;
  }
  return city ? 'Connection lost. Reconnecting.' : 'Connecting to the buses.';
}
