import { useSyncExternalStore } from 'react';
import { BusMap } from '../map/BusMap';
import type { LiveStore, LiveView } from './liveStore';

export function LivePage({ store }: { store: LiveStore }) {
  const view = useSyncExternalStore(store.subscribe, store.getState);
  const { city } = view;

  return (
    <main className="live">
      {city && <BusMap store={store} bounds={city.bounds} />}
      <header className="blind">
        <h1>{city?.city ?? 'GhostBus'}</h1>
        {city && <p>{city.mode === 'recorded' ? 'Recorded data' : 'Live'}</p>}
      </header>
      <output className="notice">{noticeFor(view)}</output>
    </main>
  );
}

function noticeFor({ connection, city }: LiveView): string | null {
  if (connection === 'connected') {
    return city?.notice ?? null;
  }
  return city ? 'Connection lost. Reconnecting.' : 'Connecting to the buses.';
}
