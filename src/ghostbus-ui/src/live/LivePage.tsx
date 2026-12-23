import { useMemo, useState, useSyncExternalStore } from 'react';
import { BusMap } from '../map/BusMap';
import { liveScene } from '../map/scene';
import { PageHeader } from '../shared/PageHeader';
import type { Selection } from '../shared/types';
import { AlertPanel } from './AlertPanel';
import { BusPanel } from './BusPanel';
import { Legend } from './Legend';
import type { LiveStore, LiveView } from './liveStore';
import { RouteSearch } from './RouteSearch';
import { StatusBar } from './StatusBar';
import { useBusDetail } from './useBusDetail';

const noTrail: never[] = [];

export function LivePage({ store }: { store: LiveStore }) {
  const view = useSyncExternalStore(store.subscribe, store.getState);
  const scene = useMemo(() => liveScene(store), [store]);
  const [searched, setSearched] = useState<string | null>(null);
  const [selection, setSelection] = useState<Selection | null>(null);

  const { city } = view;
  const hasData = city !== null && city.at > 0; // Until the first update, the server sends an empty date.
  const busId = selection?.kind === 'bus' ? selection.id : null;
  const bus = busId === null ? undefined : city?.buses.get(busId);
  const { detail, hasFailed } = useBusDetail(busId, bus?.at);

  const found = searched === null ? [] : [...(city?.buses.values() ?? [])].filter((b) => isRoute(b.route, searched));

  return (
    <main className="page">
      <div className="map-area">
        {city && (
          <BusMap
            scene={scene}
            bounds={city.bounds}
            route={found[0]?.route ?? null}
            selection={selection}
            trail={bus && detail ? detail.trail : noTrail}
            onSelect={setSelection}
          />
        )}
        <PageHeader
          title={city?.city ?? 'GhostBus'}
          subtitle={city ? (city.mode === 'recorded' ? 'Recorded data' : 'Live') : undefined}
        />
        <Legend />
      </div>
      <aside className="panel">
        {hasData && <StatusBar city={city} serverTime={store.serverTime} />}
        <output className="notice">{noticeFor(view)}</output>
        {hasData && (
          <>
            <RouteSearch
              searched={searched}
              buses={found}
              onSearch={setSearched}
              onSelect={({ id }) => setSelection({ kind: 'bus', id, from: 'list' })}
            />
            {busId !== null ? (
              <BusPanel bus={bus} detail={detail} hasFailed={hasFailed} onClose={() => setSelection(null)} />
            ) : (
              <AlertPanel
                alerts={[...city.alerts.values()]}
                selectedId={selection?.id ?? null}
                onSelect={(alert) => setSelection(alert && { kind: 'alert', id: alert.id, from: 'list' })}
              />
            )}
          </>
        )}
      </aside>
    </main>
  );
}

function isRoute(route: string | null, searched: string): boolean {
  return route?.toLowerCase() === searched.toLowerCase();
}

function noticeFor({ connection, city }: LiveView): string | null {
  if (connection === 'connected') {
    return city?.notice ?? null;
  }
  return city ? 'Connection lost. Reconnecting.' : 'Connecting to the buses.';
}
